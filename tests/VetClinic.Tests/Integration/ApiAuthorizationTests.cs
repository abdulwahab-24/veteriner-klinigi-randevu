using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Tests.Integration;

/// <summary>
/// The REST API over real HTTP with personal access tokens: no token is 401 (never a login redirect),
/// the login cookie is not accepted, another member's pet or appointment is 404, and reports are Admin-only.
/// </summary>
[Collection(AuthorizationCollection.Name)]
public class ApiAuthorizationTests(AuthorizationTestHost host)
{
    private HttpClient Client(string? token)
    {
        var client = host.CreateClient();
        if (token != null)
            client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    [Theory]
    [InlineData("/api/appointments?to=9999-12-31")]
    [InlineData("/api/reports/revenue-by-service?to=9999-12-31")]
    [InlineData("/api/reports/revenue-by-service?to=0001-01-01")]
    public async Task InclusiveDateBounds_DoNotOverflow(string url)
    {
        using var admin = Client(await host.CreateTokenAsync(host.Admin));
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(url)).StatusCode);
    }

    [Theory]
    [InlineData("/api/pets")]
    [InlineData("/api/appointments")]
    [InlineData("/api/services")]
    [InlineData("/api/reports/revenue-by-service")]
    public async Task WithoutToken_Returns401_NotARedirect(string url)
    {
        using var anonymous = Client(null);
        using var badToken = Client("vc_gecersiz-anahtar");

        foreach (var client in new[] { anonymous, badToken })
        {
            var response = await client.GetAsync(url);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Null(response.Headers.Location);
        }
    }

    [Fact]
    public async Task LoginCookie_IsNotAcceptedByTheApi()
    {
        using var signedIn = await host.SignInAsync(host.Admin);

        Assert.Equal(HttpStatusCode.Unauthorized, (await signedIn.GetAsync("/api/pets")).StatusCode);
    }

    [Fact]
    public async Task Member_ReadsOwnPet_ButAnotherMembersPetAndAppointmentAre404()
    {
        using var member = Client(await host.CreateTokenAsync(host.MemberA));

        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync($"/api/pets/{host.PetA.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync($"/api/appointments/{host.UpcomingA.Id}")).StatusCode);

        foreach (var url in new[]
                 {
                     $"/api/pets/{host.PetB.Id}", $"/api/pets/{host.PetB.Id}/vaccinations",
                     $"/api/appointments/{host.UpcomingB.Id}"
                 })
            Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync(url)).StatusCode);

        var pets = await member.GetFromJsonAsync<JsonElement>("/api/pets");
        Assert.All(pets.EnumerateArray(), p => Assert.Equal(host.OwnerA.Id, p.GetProperty("ownerId").GetInt32()));
        var appointments = await member.GetFromJsonAsync<JsonElement>("/api/appointments");
        Assert.DoesNotContain(appointments.EnumerateArray(), a => a.GetProperty("petId").GetInt32() == host.PetB.Id);
    }

    [Fact]
    public async Task Member_CannotChangeStatusOrBookForAnotherMembersRecords()
    {
        var appointment = await host.NewAppointmentAsync(host.PetB, host.VetB, 15);
        using var member = Client(await host.CreateTokenAsync(host.MemberA));

        var status = await member.PostAsJsonAsync($"/api/appointments/{appointment.Id}/status", new { status = "Cancelled" });
        Assert.Equal(HttpStatusCode.NotFound, status.StatusCode);
        Assert.Equal(AppointmentStatus.Pending, await host.StatusOfAsync(appointment.Id));

        var book = await member.PostAsJsonAsync("/api/appointments", new
        {
            petId = host.PetB.Id,
            serviceId = host.Service.Id,
            veterinarianId = host.VetB.VeterinarianId,
            start = DateTime.Today.AddDays(8).AddHours(10)
        });
        Assert.Equal(HttpStatusCode.NotFound, book.StatusCode);
    }

    [Fact]
    public async Task Veterinarian_SeesOnlyOwnAppointments_AndCannotBook()
    {
        using var vet = Client(await host.CreateTokenAsync(host.VetA));

        Assert.Equal(HttpStatusCode.NotFound, (await vet.GetAsync($"/api/appointments/{host.UpcomingB.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await vet.GetAsync($"/api/pets/{host.PetB.Id}")).StatusCode);
        var appointments = await vet.GetFromJsonAsync<JsonElement>("/api/appointments");
        Assert.All(appointments.EnumerateArray(), a => Assert.Equal(host.VetA.VeterinarianId, a.GetProperty("veterinarianId").GetInt32()));

        var book = await vet.PostAsJsonAsync("/api/appointments", new
        {
            petId = host.PetA.Id,
            serviceId = host.Service.Id,
            veterinarianId = host.VetA.VeterinarianId,
            start = DateTime.Today.AddDays(8).AddHours(10)
        });
        Assert.Equal(HttpStatusCode.Forbidden, book.StatusCode);
    }

    [Fact]
    public async Task Reports_AdminOnly()
    {
        using var admin = Client(await host.CreateTokenAsync(host.Admin));
        using var member = Client(await host.CreateTokenAsync(host.MemberA));
        using var vet = Client(await host.CreateTokenAsync(host.VetA));

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/reports/revenue-by-service")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/reports/revenue-by-service")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await vet.GetAsync("/api/reports/revenue-by-service")).StatusCode);
    }

    [Fact]
    public async Task RevokedToken_IsRejected()
    {
        var token = await host.CreateTokenAsync(host.MemberA);
        using var member = Client(token);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/pets")).StatusCode);

        await host.QueryAsync(async db =>
        {
            foreach (var t in db.McpAccessTokens.Where(t => t.UserId == host.MemberA.Id))
                t.RevokedAt = DateTime.Now;
            return await db.SaveChangesAsync();
        });

        Assert.Equal(HttpStatusCode.Unauthorized, (await member.GetAsync("/api/pets")).StatusCode);
    }
}
