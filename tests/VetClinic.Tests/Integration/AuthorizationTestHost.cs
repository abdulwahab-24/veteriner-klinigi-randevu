using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Services;

namespace VetClinic.Tests.Integration;

[CollectionDefinition(Name)]
public class AuthorizationCollection : ICollectionFixture<AuthorizationTestHost>
{
    public const string Name = "Authorization";
}

/// <summary>
/// Runs the real web application (Program.cs: cookie login, roles, token authentication, controllers)
/// in memory against a temporary LocalDB database, and creates two members, two veterinarians and an
/// Admin with their own pets, appointments, examination records and vaccinations. Tests sign in through
/// the real login form and call the pages over HTTP, so the whole path is checked:
/// HTTP -> authentication -> [Authorize] roles -> controller -> service ownership rules -> SQL Server.
/// </summary>
public sealed partial class AuthorizationTestHost : IAsyncLifetime
{
    public const string Password = "Test12345";

    public TestDatabase Database { get; } = new();
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    public TestUser Admin { get; private set; } = null!;
    public TestUser MemberA { get; private set; } = null!;
    public TestUser MemberB { get; private set; } = null!;
    public TestUser VetA { get; private set; } = null!;
    public TestUser VetB { get; private set; } = null!;

    /// <summary>Member A's pet; it has appointments only with veterinarian A.</summary>
    public Pet PetA { get; private set; } = null!;
    /// <summary>Member B's pet; it has appointments only with veterinarian B.</summary>
    public Pet PetB { get; private set; } = null!;
    public Owner OwnerA { get; private set; } = null!;
    public Owner OwnerB { get; private set; } = null!;
    public ClinicService Service { get; private set; } = null!;

    /// <summary>Upcoming, pending appointments (read-only in the tests; status changes use their own appointments).</summary>
    public Appointment UpcomingA { get; private set; } = null!;
    public Appointment UpcomingB { get; private set; } = null!;
    /// <summary>Past, completed appointments that already have an examination record.</summary>
    public Appointment PastB { get; private set; } = null!;
    public ExaminationRecord ExaminationA { get; private set; } = null!;
    public ExaminationRecord ExaminationB { get; private set; } = null!;
    public Vaccination VaccinationA { get; private set; } = null!;
    public Vaccination VaccinationB { get; private set; } = null!;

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

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VetClinicDbContext>();

        Admin = await CreateUserAsync(scope, "admin", AppRoles.Admin);
        MemberA = await CreateUserAsync(scope, "uye.a", AppRoles.Member);
        MemberB = await CreateUserAsync(scope, "uye.b", AppRoles.Member);
        VetA = await CreateUserAsync(scope, "hekim.a", AppRoles.Veterinarian);
        VetB = await CreateUserAsync(scope, "hekim.b", AppRoles.Veterinarian);

        OwnerA = await TestData.OwnerAsync(db, "Ayse", MemberA.Id);
        OwnerB = await TestData.OwnerAsync(db, "Mehmet", MemberB.Id);
        PetA = await TestData.PetAsync(db, OwnerA, "Pamuk");
        PetB = await TestData.PetAsync(db, OwnerB, "Karabas", Species.Dog);
        var vetA = await VeterinarianProfileAsync(db, VetA, "Ali");
        var vetB = await VeterinarianProfileAsync(db, VetB, "Zeynep");
        Service = await TestData.ServiceAsync(db, "Yetki Muayenesi");

        UpcomingA = await TestData.AppointmentAsync(db, PetA, vetA, Service, DateTime.Today.AddDays(5).AddHours(10), createdByUserId: MemberA.Id);
        UpcomingB = await TestData.AppointmentAsync(db, PetB, vetB, Service, DateTime.Today.AddDays(5).AddHours(11), createdByUserId: MemberB.Id);
        var pastA = await TestData.AppointmentAsync(db, PetA, vetA, Service, DateTime.Today.AddDays(-3).AddHours(10), AppointmentStatus.Completed, MemberA.Id);
        PastB = await TestData.AppointmentAsync(db, PetB, vetB, Service, DateTime.Today.AddDays(-3).AddHours(11), AppointmentStatus.Completed, MemberB.Id);
        ExaminationA = await ExaminationAsync(db, pastA, "Tani-A-Gizli");
        ExaminationB = await ExaminationAsync(db, PastB, "Tani-B-Gizli");
        VaccinationA = await TestData.VaccinationAsync(db, PetA, vetA, "Asi-A-Kuduz", DateTime.Today.AddDays(-3), null);
        VaccinationB = await TestData.VaccinationAsync(db, PetB, vetB, "Asi-B-Karma", DateTime.Today.AddDays(-3), null);

        VetA = VetA with { VeterinarianId = vetA.Id };
        VetB = VetB with { VeterinarianId = vetB.Id };
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await Database.DisposeAsync();
    }

    /// <summary>
    /// A client that keeps cookies and does not follow redirects, so 302 answers can be checked.
    /// <paramref name="factory"/> is for a variant of <see cref="Factory"/> with replaced services.
    /// </summary>
    public HttpClient CreateClient(WebApplicationFactory<Program>? factory = null) =>
        (factory ?? Factory).CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true
        });

    /// <summary>Signs in through the real login form (with its anti-forgery token) and returns the client.</summary>
    public async Task<HttpClient> SignInAsync(TestUser user, WebApplicationFactory<Program>? factory = null)
    {
        var client = CreateClient(factory);
        var form = await FormTokenAsync(client, "/Account/Login");
        var response = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = form,
            ["Email"] = user.Email,
            ["Password"] = Password
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Dashboard", response.Headers.Location?.OriginalString);
        return client;
    }

    /// <summary>Posts a form like the browser does: the anti-forgery token is taken from the signed-in user's dashboard.</summary>
    public static async Task<HttpResponseMessage> PostFormAsync(HttpClient client, string url, Dictionary<string, string>? fields = null)
    {
        var values = new Dictionary<string, string>(fields ?? [])
        {
            ["__RequestVerificationToken"] = await FormTokenAsync(client, "/Dashboard")
        };
        return await client.PostAsync(url, new FormUrlEncodedContent(values));
    }

    /// <summary>Posts a multipart form with one file (a photo upload), with the anti-forgery token like <see cref="PostFormAsync"/>.</summary>
    public static async Task<HttpResponseMessage> PostMultipartAsync(
        HttpClient client, string url, Dictionary<string, string> fields, string fileField, string fileName, byte[] bytes, string contentType)
    {
        var content = new MultipartFormDataContent
        {
            { new StringContent(await FormTokenAsync(client, "/Dashboard")), "__RequestVerificationToken" }
        };
        foreach (var (name, value) in fields)
            content.Add(new StringContent(value), name);
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        content.Add(file, fileField, fileName);
        return await client.PostAsync(url, content);
    }

    public async Task<string> CreateTokenAsync(TestUser user)
    {
        using var scope = Factory.Services.CreateScope();
        var (token, error) = await scope.ServiceProvider.GetRequiredService<AccessTokenService>()
            .CreateAsync(user.Id, "Yetki testi", 30);
        Assert.Null(error);
        return token!;
    }

    public async Task<T> QueryAsync<T>(Func<VetClinicDbContext, Task<T>> query)
    {
        await using var db = Database.CreateContext();
        return await query(db);
    }

    /// <summary>A new upcoming pending appointment (for tests that change status, so shared rows stay unchanged).</summary>
    public async Task<Appointment> NewAppointmentAsync(Pet pet, TestUser vet, int hour)
    {
        await using var db = Database.CreateContext();
        var veterinarian = await db.Veterinarians.SingleAsync(v => v.Id == vet.VeterinarianId);
        return await TestData.AppointmentAsync(db, pet, veterinarian, Service, DateTime.Today.AddDays(6).AddHours(hour));
    }

    public Task<AppointmentStatus> StatusOfAsync(int appointmentId) =>
        QueryAsync(db => db.Appointments.Where(a => a.Id == appointmentId).Select(a => a.Status).SingleAsync());

    private static async Task<string> FormTokenAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var match = AntiForgeryInput().Match(await response.Content.ReadAsStringAsync());
        Assert.True(match.Success, $"No anti-forgery token on {url}");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex AntiForgeryInput();

    private static async Task<TestUser> CreateUserAsync(IServiceScope scope, string name, string role)
    {
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"{name}.{Guid.NewGuid():N}@yetki.test";
        var user = new ApplicationUser { UserName = email, Email = email, FullName = name, CreatedAt = DateTime.Now };
        var created = await userManager.CreateAsync(user, Password);
        Assert.True(created.Succeeded, string.Join(", ", created.Errors.Select(e => e.Description)));
        await userManager.AddToRoleAsync(user, role);
        return new TestUser(user.Id, email, role);
    }

    private static async Task<Veterinarian> VeterinarianProfileAsync(VetClinicDbContext db, TestUser user, string firstName)
    {
        var vet = new Veterinarian
        {
            UserId = user.Id, FirstName = firstName, LastName = "Hekim",
            LicenseNo = Guid.NewGuid().ToString("N")[..12], CreatedAt = DateTime.Now
        };
        db.Veterinarians.Add(vet);
        await db.SaveChangesAsync();
        return vet;
    }

    private static async Task<ExaminationRecord> ExaminationAsync(VetClinicDbContext db, Appointment appointment, string diagnosis)
    {
        var record = new ExaminationRecord
        {
            AppointmentId = appointment.Id,
            PetId = appointment.PetId,
            VeterinarianId = appointment.VeterinarianId,
            ExaminationDate = appointment.StartDateTime,
            Diagnosis = diagnosis,
            CreatedAt = DateTime.Now
        };
        db.ExaminationRecords.Add(record);
        await db.SaveChangesAsync();
        return record;
    }
}

public record TestUser(string Id, string Email, string Role, int? VeterinarianId = null);
