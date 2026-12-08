using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Tests.Data;

public class DbSeederTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private const string AdminEmail = "admin.test@sakarya.edu.tr";
    private const string AdminPassword = "abc"; // short on purpose: only the seeded admin may bypass the 8-character policy

    private static readonly Dictionary<string, string?> AdminSettings = new()
    {
        ["AdminAccount:Email"] = AdminEmail,
        ["AdminAccount:Password"] = AdminPassword
    };

    private async Task SeedAsync()
    {
        await using var services = database.CreateServices(AdminSettings);
        using var scope = services.CreateScope();
        await DbSeeder.SeedAsync(scope.ServiceProvider);
    }

    [Fact]
    public async Task Seed_CreatesRolesAdminAndClinicData()
    {
        await SeedAsync();

        await using var services = database.CreateServices();
        using var scope = services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider.GetRequiredService<VetClinicDbContext>();

        Assert.Equal(AppRoles.All.OrderBy(r => r), await db.Roles.Select(r => r.Name!).OrderBy(r => r).ToListAsync());

        var admin = await userManager.FindByEmailAsync(AdminEmail);
        Assert.NotNull(admin);
        Assert.True(await userManager.IsInRoleAsync(admin, AppRoles.Admin));
        Assert.True(await userManager.CheckPasswordAsync(admin, AdminPassword));

        Assert.Equal(5, await db.Specialties.CountAsync());
        Assert.Equal(5, await db.ClinicServices.CountAsync());
        Assert.Equal(7, await db.ClinicWorkingHours.CountAsync());
        Assert.True((await db.ClinicWorkingHours.SingleAsync(h => h.DayOfWeek == DayOfWeek.Sunday)).IsClosed);
    }

    [Fact]
    public async Task Seed_RunTwice_DoesNotDuplicateData()
    {
        await SeedAsync();
        await SeedAsync();

        await using var db = database.CreateContext();
        Assert.Equal(3, await db.Roles.CountAsync());
        Assert.Equal(1, await db.Users.CountAsync(u => u.Email == AdminEmail));
        Assert.Equal(1, await db.UserRoles.CountAsync());
        Assert.Equal(5, await db.Specialties.CountAsync());
        Assert.Equal(5, await db.ClinicServices.CountAsync());
        Assert.Equal(7, await db.ClinicWorkingHours.CountAsync());
    }
}

public class DbSeederWithoutAdminSettingsTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    [Fact]
    public async Task Seed_WithoutAdminSettings_CreatesNoUser_ButSeedsTheRest()
    {
        await using var services = database.CreateServices();
        using (var scope = services.CreateScope())
        {
            await DbSeeder.SeedAsync(scope.ServiceProvider);
        }

        await using var db = database.CreateContext();
        Assert.Equal(0, await db.Users.CountAsync());
        Assert.Equal(3, await db.Roles.CountAsync());
        Assert.Equal(5, await db.ClinicServices.CountAsync());
    }
}
