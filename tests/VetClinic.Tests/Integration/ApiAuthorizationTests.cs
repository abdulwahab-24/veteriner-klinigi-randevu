using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Dtos;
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
    public async Task VeterinarianListing_ReturnsActiveDtoRecordsFromDatabase()
    {
        using var member = Client(await host.CreateTokenAsync(host.MemberA));

        var response = await member.GetAsync("/api/veterinarians");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var vets = await response.Content.ReadFromJsonAsync<List<VeterinarianDto>>();
        Assert.NotNull(vets);
        Assert.Contains(vets, vet => vet.Id == host.VetA.VeterinarianId && vet.IsActive);
        Assert.Contains(vets, vet => vet.Id == host.VetB.VeterinarianId && vet.IsActive);
    }

    [Fact]
    public async Task Availability_ReturnsSlotsCalculatedFromTheTestDatabaseSchedule()
    {
        var testSchedule = await host.QueryAsync(async db =>
        {
            var clinic = await db.ClinicWorkingHours.AsNoTracking().Where(h => !h.IsClosed).OrderBy(h => h.DayOfWeek).FirstAsync();
            var date = DateOnly.FromDateTime(DateTime.Today.AddDays(14));
            while (date.DayOfWeek != clinic.DayOfWeek) date = date.AddDays(1);
            var link = await db.VeterinarianClinicServices.SingleOrDefaultAsync(s => s.VeterinarianId == host.VetA.VeterinarianId && s.ServiceId == host.Service.Id);
            var createdLink = link == null;
            if (createdLink)
            {
                link = new VeterinarianClinicService { VeterinarianId = host.VetA.VeterinarianId!.Value, ServiceId = host.Service.Id, IsActive = true };
                db.VeterinarianClinicServices.Add(link);
            }
            var availability = new VeterinarianAvailability
            {
                VeterinarianId = host.VetA.VeterinarianId!.Value,
                DayOfWeek = clinic.DayOfWeek,
                StartTime = clinic.OpenTime,
                EndTime = clinic.CloseTime
            };
            db.VeterinarianAvailabilities.Add(availability);
            await db.SaveChangesAsync();
            return (date, availability.Id, createdLink);
        });

        try
        {
            using var member = Client(await host.CreateTokenAsync(host.MemberA));
            var response = await member.GetAsync($"/api/availability?serviceId={host.Service.Id}&date={testSchedule.date:yyyy-MM-dd}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var available = await response.Content.ReadFromJsonAsync<List<AvailableVeterinarianDto>>();
            Assert.NotNull(available);
            var vet = Assert.Single(available, v => v.VeterinarianId == host.VetA.VeterinarianId);
            Assert.NotEmpty(vet.Slots);
        }
        finally
        {
            await host.QueryAsync(async db =>
            {
                var availability = await db.VeterinarianAvailabilities.SingleAsync(a => a.Id == testSchedule.Id);
                db.VeterinarianAvailabilities.Remove(availability);
                if (testSchedule.createdLink)
                {
                    var link = await db.VeterinarianClinicServices.SingleAsync(s => s.VeterinarianId == host.VetA.VeterinarianId && s.ServiceId == host.Service.Id);
                    db.VeterinarianClinicServices.Remove(link);
                }
                return await db.SaveChangesAsync();
            });
        }
    }

    [Fact]
    public async Task VaccinationSchedule_ReturnsOwnPetHistory_AndHidesAnotherMembersPet()
    {
        using var member = Client(await host.CreateTokenAsync(host.MemberA));

        var response = await member.GetAsync($"/api/pets/{host.PetA.Id}/vaccinations");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var schedule = await response.Content.ReadFromJsonAsync<VaccinationScheduleDto>();
        Assert.NotNull(schedule);
        Assert.Equal(host.PetA.Id, schedule.PetId);
        Assert.Contains(schedule.History, v => v.Id == host.VaccinationA.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync($"/api/pets/{host.PetB.Id}/vaccinations")).StatusCode);
    }

    [Fact]
    public async Task RevenueReport_GroupsRealCompletedAppointmentsAndCountsStatuses()
    {
        using var admin = Client(await host.CreateTokenAsync(host.Admin));
        var day = DateOnly.FromDateTime(host.PastB.StartDateTime);

        var response = await admin.GetAsync($"/api/reports/revenue-by-service?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var report = await response.Content.ReadFromJsonAsync<RevenueReportDto>();
        Assert.NotNull(report);
        var expected = await host.QueryAsync(db => db.Appointments.AsNoTracking()
            .Where(a => a.StartDateTime >= day.ToDateTime(TimeOnly.MinValue) && a.StartDateTime <= day.ToDateTime(TimeOnly.MaxValue))
            .GroupBy(a => a.ServiceNameSnapshot)
            .Select(g => new { Name = g.Key, Count = g.Count(), Completed = g.Count(a => a.Status == AppointmentStatus.Completed), Revenue = g.Where(a => a.Status == AppointmentStatus.Completed).Select(a => (decimal?)a.ServicePriceSnapshot).Sum() ?? 0m })
            .ToListAsync());
        Assert.Equal(expected.Sum(x => x.Revenue), report.TotalRevenue);
        foreach (var item in expected)
        {
            var row = Assert.Single(report.Services, service => service.ServiceName == item.Name);
            Assert.Equal(item.Count, row.TotalAppointments);
            Assert.Equal(item.Completed, row.CompletedAppointments);
            Assert.Equal(item.Revenue, row.TotalRevenue);
        }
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
