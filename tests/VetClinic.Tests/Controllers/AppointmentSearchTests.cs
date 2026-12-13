using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using VetClinic.Web.Controllers;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;
using VetClinic.Web.Services;

namespace VetClinic.Tests.Controllers;

/// <summary>
/// Appointment list search: matches the pet, owner, veterinarian or service, combines with the
/// other filters, and never shows a member another member's appointments.
/// Runs against a temporary SQL Server database created from the migrations.
/// </summary>
public class AppointmentSearchTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static string Unique(string prefix) => prefix + Guid.NewGuid().ToString("N")[..8];

    private static AppointmentsController ControllerFor(VetClinicDbContext db, ApplicationUser user, string role) =>
        new(db, new CurrentUserService(db), new PetService(db), new AppointmentService(db))
        {
            TempData = new TempDataDictionary(new DefaultHttpContext(), new NoTempDataStore()),
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.NameIdentifier, user.Id), new Claim(ClaimTypes.Role, role)], "Test"))
                }
            }
        };

    private static async Task<List<AppointmentRowViewModel>> ListAsync(
        AppointmentsController controller, string? search, AppointmentStatus? status = null, string period = "all")
    {
        var result = await controller.Index(status, search, period);
        return Assert.IsType<List<AppointmentRowViewModel>>(Assert.IsType<ViewResult>(result).Model);
    }

    private static async Task<ApplicationUser> AdminAsync(VetClinicDbContext db) =>
        await TestData.UserAsync(db, $"admin.{Guid.NewGuid():N}@test");

    [Fact]
    public async Task Search_MatchesPetOwnerVeterinarianAndService()
    {
        await using var db = database.CreateContext();
        var petName = Unique("Pet");
        var ownerName = Unique("Sahip");
        var vetName = Unique("Hekim");
        var serviceName = Unique("Hizmet");
        var vet = await TestData.VeterinarianAsync(db, vetName);
        var service = await TestData.ServiceAsync(db, serviceName);
        var pet = await TestData.PetAsync(db, await TestData.OwnerAsync(db, ownerName), petName);
        var appointment = await TestData.AppointmentAsync(db, pet, vet, service, DateTime.Today.AddDays(4).AddHours(10));

        var other = await TestData.AppointmentAsync(db,
            await TestData.PetAsync(db, await TestData.OwnerAsync(db, Unique("Baska")), Unique("Pet")),
            await TestData.VeterinarianAsync(db, Unique("Hekim")),
            await TestData.ServiceAsync(db, Unique("Hizmet")),
            DateTime.Today.AddDays(4).AddHours(11));

        var controller = ControllerFor(db, await AdminAsync(db), AppRoles.Admin);
        foreach (var term in new[] { petName, ownerName, vetName, serviceName, "  " + petName + "  " })
        {
            var rows = await ListAsync(controller, term);
            Assert.Equal(appointment.Id, Assert.Single(rows).Id);
        }

        Assert.Equal(petName, controller.ViewData["Search"]);
        Assert.Contains(await ListAsync(controller, null), r => r.Id == other.Id);
    }

    [Fact]
    public async Task Search_CombinesWithStatusFilter()
    {
        await using var db = database.CreateContext();
        var petName = Unique("Pet");
        var vet = await TestData.VeterinarianAsync(db, "Ali");
        var service = await TestData.ServiceAsync(db, Unique("Hizmet"));
        var pet = await TestData.PetAsync(db, await TestData.OwnerAsync(db, "Ayşe"), petName);
        var pending = await TestData.AppointmentAsync(db, pet, vet, service, DateTime.Today.AddDays(6).AddHours(10));
        await TestData.AppointmentAsync(db, pet, vet, service, DateTime.Today.AddDays(6).AddHours(11), AppointmentStatus.Approved);

        var controller = ControllerFor(db, await AdminAsync(db), AppRoles.Admin);

        Assert.Equal(2, (await ListAsync(controller, petName)).Count);
        Assert.Equal(pending.Id, Assert.Single(await ListAsync(controller, petName, AppointmentStatus.Pending)).Id);
    }

    [Fact]
    public async Task Member_SearchOnlyFindsOwnAppointments()
    {
        await using var db = database.CreateContext();
        var sharedName = Unique("Pamuk");
        var vet = await TestData.VeterinarianAsync(db, "Ali");
        var service = await TestData.ServiceAsync(db, Unique("Hizmet"));

        var user = await TestData.UserAsync(db, $"member.{Guid.NewGuid():N}@test");
        var owner = await TestData.OwnerAsync(db, "Ayşe", user.Id);
        var own = await TestData.AppointmentAsync(db,
            await TestData.PetAsync(db, owner, sharedName), vet, service, DateTime.Today.AddDays(7).AddHours(10));
        await TestData.AppointmentAsync(db,
            await TestData.PetAsync(db, await TestData.OwnerAsync(db, "Mehmet"), sharedName), vet, service,
            DateTime.Today.AddDays(7).AddHours(11));

        var rows = await ListAsync(ControllerFor(db, user, AppRoles.Member), sharedName);

        Assert.Equal(own.Id, Assert.Single(rows).Id);
    }

    private sealed class NoTempDataStore : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
}
