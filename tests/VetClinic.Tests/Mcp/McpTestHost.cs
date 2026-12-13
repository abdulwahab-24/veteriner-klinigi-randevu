using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Services;

namespace VetClinic.Tests.Mcp;

/// <summary>
/// Runs the real web application (Program.cs: authentication, /mcp endpoint, services) in memory,
/// pointed at a temporary LocalDB database. Tests talk to it with the official MCP C# client over
/// Streamable HTTP, exactly like an AI assistant would, so the whole path is exercised:
/// HTTP -> token authentication -> MCP JSON-RPC -> tool -> shared service -> SQL Server.
/// </summary>
public sealed class McpTestHost : IAsyncLifetime
{
    public TestDatabase Database { get; } = new();
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await Database.InitializeAsync();
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            // "Testing" instead of Development: the developer's user-secrets (Admin password) are not loaded.
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:DefaultConnection", Database.ConnectionString);
        });
        Factory.ClientOptions.BaseAddress = new Uri("https://localhost");
        Factory.CreateClient().Dispose(); // starts the app: runs DbSeeder (roles, clinic hours) once
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await Database.DisposeAsync();
    }

    public HttpClient CreateHttpClient(string? token = null)
    {
        var client = Factory.CreateClient();
        if (token != null)
            client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    /// <summary>Connects an MCP client (initialize handshake included) with the given access token.</summary>
    public async Task<McpClient> ConnectAsync(string token)
    {
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(Factory.Server.BaseAddress, "/mcp"),
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {token}" }
            },
            Factory.CreateClient(),
            ownsHttpClient: true);
        return await McpClient.CreateAsync(transport);
    }

    /// <summary>A registered member (same as the Register page: Member role + linked owner profile) and a token.</summary>
    public async Task<(string UserId, Owner Owner, string Token)> CreateMemberAsync(string firstName)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VetClinicDbContext>();
        var user = await CreateUserAsync(scope, AppRoles.Member);
        var owner = await TestData.OwnerAsync(db, firstName, user.Id);
        return (user.Id, owner, await CreateTokenAsync(scope, user.Id));
    }

    /// <summary>A veterinarian account linked to a veterinarian profile, and a token.</summary>
    public async Task<(Veterinarian Vet, string Token)> CreateVeterinarianUserAsync(string firstName)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VetClinicDbContext>();
        var user = await CreateUserAsync(scope, AppRoles.Veterinarian);
        var vet = new Veterinarian
        {
            UserId = user.Id, FirstName = firstName, LastName = "Hekim",
            LicenseNo = Guid.NewGuid().ToString("N")[..12], CreatedAt = DateTime.Now
        };
        db.Veterinarians.Add(vet);
        await db.SaveChangesAsync();
        return (vet, await CreateTokenAsync(scope, user.Id));
    }

    private static async Task<ApplicationUser> CreateUserAsync(IServiceScope scope, string role)
    {
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"mcp.{Guid.NewGuid():N}@test.local";
        var user = new ApplicationUser { UserName = email, Email = email, FullName = email, CreatedAt = DateTime.Now };
        var created = await userManager.CreateAsync(user, "Test12345");
        Assert.True(created.Succeeded, string.Join(", ", created.Errors.Select(e => e.Description)));
        await userManager.AddToRoleAsync(user, role);
        return user;
    }

    private static async Task<string> CreateTokenAsync(IServiceScope scope, string userId)
    {
        var (token, error) = await scope.ServiceProvider.GetRequiredService<AccessTokenService>().CreateAsync(userId, "MCP test", 30);
        Assert.Null(error);
        return token!;
    }

    /// <summary>The text of a tool result (JSON on success, a Turkish message on error).</summary>
    public static string Text(CallToolResult result) =>
        Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;

    public static JsonElement Json(CallToolResult result)
    {
        Assert.True(result.IsError != true, Text(result));
        return JsonDocument.Parse(Text(result)).RootElement;
    }
}
