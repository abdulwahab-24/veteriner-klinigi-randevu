using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Tests;

/// <summary>
/// A temporary LocalDB database for integration tests. It is created from the real migrations
/// before the tests of a class run, and deleted afterwards. The development database
/// (VetClinicDb) is never used.
/// </summary>
public sealed class TestDatabase : IAsyncLifetime
{
    public string ConnectionString { get; } =
        $"Server=(localdb)\\MSSQLLocalDB;Database=VetClinic_Test_{Guid.NewGuid():N};" +
        "Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

    public VetClinicDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<VetClinicDbContext>().UseSqlServer(ConnectionString).Options);

    /// <summary>Builds the same services the web application uses, pointed at the test database.</summary>
    public ServiceProvider CreateServices(Dictionary<string, string?>? settings = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(
            new ConfigurationBuilder().AddInMemoryCollection(settings ?? []).Build());
        services.AddDbContext<VetClinicDbContext>(o => o.UseSqlServer(ConnectionString));
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireNonAlphanumeric = false;
                options.User.RequireUniqueEmail = true;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<VetClinicDbContext>();

        return services.BuildServiceProvider();
    }

    public async Task InitializeAsync()
    {
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = CreateContext();
        await db.Database.EnsureDeletedAsync();
    }
}
