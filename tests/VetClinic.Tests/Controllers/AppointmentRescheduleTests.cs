using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Controllers;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;
using VetClinic.Web.Services;

namespace VetClinic.Tests.Controllers;

/// <summary>
/// Appointment reschedule (edit): moving to a new time keeps every booking rule, the appointment's own
/// time does not block it, only allowed users can do it, and another member's appointment is not found.
/// Runs against a temporary SQL Server database created from the migrations.
/// </summary>
public class AppointmentRescheduleTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    /// <summary>A Monday at least 3 days ahead, so every test slot is in the future.</summary>
    private static readonly DateOnly Monday = NextMonday();

    private static DateOnly NextMonday()
    {
        var day = DateOnly.FromDateTime(DateTime.Today.AddDays(3));
        while (day.DayOfWeek != DayOfWeek.Monday)
            day = day.AddDays(1);
        return day;
    }

    private static DateTime At(int hour, int minute = 0) => Monday.ToDateTime(new TimeOnly(hour, minute));

    /// <summary>A vet who works Monday 09:00-12:00 and offers one 30-minute service.</summary>
    private static async Task<(Veterinarian Vet, ClinicService Service)> VetWithServiceAsync(VetClinicDbContext db, ClinicService? service = null)
    {
        if (!await db.ClinicWorkingHours.AnyAsync())
        {
            foreach (var day in Enum.GetValues<DayOfWeek>())
                db.ClinicWorkingHours.Add(new ClinicWorkingHour
                {
                    DayOfWeek = day,
                    OpenTime = new TimeOnly(9, 0),
                    CloseTime = new TimeOnly(18, 0),
                    IsClosed = day == DayOfWeek.Sunday
                });
            await db.SaveChangesAsync();
        }

        var vet = await TestData.VeterinarianAsync(db, "Ali");
        service ??= await TestData.ServiceAsync(db, "Hizmet-" + Guid.NewGuid().ToString("N")[..8]);
        db.VeterinarianClinicServices.Add(new VeterinarianClinicService { VeterinarianId = vet.Id, ServiceId = service.Id });
        db.VeterinarianAvailabilities.Add(new VeterinarianAvailability
        {
            VeterinarianId = vet.Id, DayOfWeek = DayOfWeek.Monday, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(12, 0)
        });
        await db.SaveChangesAsync();
        return (vet, service);
    }

    private static async Task<CurrentUser> AdminAsync(VetClinicDbContext db) =>
        new((await TestData.UserAsync(db, $"admin.{Guid.NewGuid():N}@test")).Id, IsAdmin: true, OwnerId: null, VeterinarianId: null);

    private static async Task<(Owner Owner, ApplicationUser User)> MemberAsync(VetClinicDbContext db, string name)
    {
        var user = await TestData.UserAsync(db, $"{name.ToLowerInvariant()}.{Guid.NewGuid():N}@test");
        return (await TestData.OwnerAsync(db, name, user.Id), user);
    }

    // ----- Service -----

    [Fact]
    public async Task Reschedule_MovesTheAppointment_AndAsksForApprovalAgain()
    {
        await using var db = database.CreateContext();
        var (vet, service) = await VetWithServiceAsync(db);
        var pet = await TestData.PetAsync(db, await TestData.OwnerAsync(db, "Ayşe"), "Pamuk");
        var appointment = await TestData.AppointmentAsync(db, pet, vet, service, At(9), AppointmentStatus.Approved);
        var admin = await AdminAsync(db);

        var error = await new AppointmentService(db).RescheduleAsync(admin, appointment.Id, vet.Id, At(11));

        Assert.Null(error);
        await using var check = database.CreateContext();
        var saved = await check.Appointments.SingleAsync(a => a.Id == appointment.Id);
        Assert.Equal(At(11), saved.StartDateTime);
        Assert.Equal(At(11, 30), saved.EndDateTime);
        Assert.Equal(AppointmentStatus.Pending, saved.Status);
        Assert.Equal(admin.UserId, saved.StatusChangedByUserId);
        Assert.Equal(service.Price, saved.ServicePriceSnapshot);
    }

    [Fact]
    public async Task Reschedule_ToAPastDay_IsRefusedWithThePastTimeMessage_AndNothingChanges()
    {
        await using var db = database.CreateContext();
        var (vet, service) = await VetWithServiceAsync(db);
        var pet = await TestData.PetAsync(db, await TestData.OwnerAsync(db, "Ayşe"), "Pamuk");
        var appointment = await TestData.AppointmentAsync(db, pet, vet, service, At(9));
        var admin = await AdminAsync(db);

        var error = await new AppointmentService(db).RescheduleAsync(admin, appointment.Id, vet.Id, DateTime.Today.AddDays(-3).AddHours(10));

        Assert.Equal(AppointmentService.PastTimeMessage, error);
        await using var check = database.CreateContext();
        Assert.Equal(At(9), (await check.Appointments.SingleAsync(a => a.Id == appointment.Id)).StartDateTime);
    }

    [Fact]
    public async Task Reschedule_IntoAnotherAppointmentOfTheVet_IsRefused()
    {
        await using var db = database.CreateContext();
        var (vet, service) = await VetWithServiceAsync(db);
        var pet = await TestData.PetAsync(db, await TestData.OwnerAsync(db, "Ayşe"), "Pamuk");
        var otherPet = await TestData.PetAsync(db, await TestData.OwnerAsync(db, "Mehmet"), "Karabaş");
        var appointment = await TestData.AppointmentAsync(db, pet, vet, service, At(9));
        await TestData.AppointmentAsync(db, otherPet, vet, service, At(11)); // 11:00-11:30 taken

        var error = await new AppointmentService(db).RescheduleAsync(await AdminAsync(db), appointment.Id, vet.Id, At(11, 15));

        Assert.Equal("Bu saat aralığında hekimin başka bir randevusu var.", error);
        await using var check = database.CreateContext();
        Assert.Equal(At(9), (await check.Appointments.SingleAsync(a => a.Id == appointment.Id)).StartDateTime);
    }

    [Fact]
    public async Task Reschedule_IntoAnotherAppointmentOfThePet_IsRefused()
    {
        await using var db = database.CreateContext();
        var (vet, service) = await VetWithServiceAsync(db);
        var (otherVet, _) = await VetWithServiceAsync(db, service);
        var pet = await TestData.PetAsync(db, await TestData.OwnerAsync(db, "Ayşe"), "Pamuk");
        var appointment = await TestData.AppointmentAsync(db, pet, vet, service, At(9));
        await TestData.AppointmentAsync(db, pet, otherVet, service, At(10)); // the pet is busy 10:00-10:30

        var error = await new AppointmentService(db).RescheduleAsync(await AdminAsync(db), appointment.Id, vet.Id, At(10));

        Assert.Equal("Evcil hayvanınızın bu saat aralığında başka bir randevusu var.", error);
    }

    [Fact]
    public async Task Reschedule_ByAFewMinutes_DoesNotCollideWithItself()
    {
        await using var db = database.CreateContext();
        var (vet, service) = await VetWithServiceAsync(db);
        var pet = await TestData.PetAsync(db, await TestData.OwnerAsync(db, "Ayşe"), "Pamuk");
        var appointment = await TestData.AppointmentAsync(db, pet, vet, service, At(10));
        var appointmentService = new AppointmentService(db);

        var slots = await appointmentService.GetAvailableSlotsAsync(vet.Id, service.Id, Monday, pet.Id, appointment.Id);
        Assert.Contains(slots, s => s.Start == At(10, 15));

        Assert.Null(await appointmentService.RescheduleAsync(await AdminAsync(db), appointment.Id, vet.Id, At(10, 15)));
    }

    [Fact]
    public async Task Reschedule_OfACompletedAppointment_IsRefused()
    {
        await using var db = database.CreateContext();
        var (vet, service) = await VetWithServiceAsync(db);
        var pet = await TestData.PetAsync(db, await TestData.OwnerAsync(db, "Ayşe"), "Pamuk");
        var appointment = await TestData.AppointmentAsync(db, pet, vet, service, At(9), AppointmentStatus.Completed);

        var error = await new AppointmentService(db).RescheduleAsync(await AdminAsync(db), appointment.Id, vet.Id, At(11));

        Assert.Equal("Bu randevu değiştirilemez.", error);
    }

    [Fact]
    public async Task Veterinarian_CannotMoveTheAppointmentToAnotherVeterinarian()
    {
        await using var db = database.CreateContext();
        var (vet, service) = await VetWithServiceAsync(db);
        var (otherVet, _) = await VetWithServiceAsync(db, service);
        var pet = await TestData.PetAsync(db, await TestData.OwnerAsync(db, "Ayşe"), "Pamuk");
        var appointment = await TestData.AppointmentAsync(db, pet, vet, service, At(9));
        var asVet = new CurrentUser(vet.UserId, IsAdmin: false, OwnerId: null, VeterinarianId: vet.Id);
        var appointmentService = new AppointmentService(db);

        Assert.Equal("Randevuyu yalnızca kendi takviminizde değiştirebilirsiniz.",
            await appointmentService.RescheduleAsync(asVet, appointment.Id, otherVet.Id, At(11)));
        Assert.Null(await appointmentService.RescheduleAsync(asVet, appointment.Id, vet.Id, At(11)));
    }

    // ----- Controller -----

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

    [Fact]
    public async Task Member_CanOpenAndSaveTheEditPage_ForOwnAppointment()
    {
        await using var db = database.CreateContext();
        var (vet, service) = await VetWithServiceAsync(db);
        var (owner, user) = await MemberAsync(db, "Ayşe");
        var pet = await TestData.PetAsync(db, owner, "Pamuk");
        var appointment = await TestData.AppointmentAsync(db, pet, vet, service, At(9));
        var controller = ControllerFor(db, user, AppRoles.Member);

        var page = Assert.IsType<ViewResult>(await controller.Edit(appointment.Id, Monday, null));
        var model = Assert.IsType<AppointmentEditViewModel>(page.Model);
        Assert.True(model.CanChooseVeterinarian);
        var slots = Assert.Single(model.AvailableVeterinarians).Slots;
        Assert.DoesNotContain(slots, s => s.Start == At(9)); // the current time is not offered as a change

        var input = new AppointmentEditViewModel { Date = Monday, Slot = $"{vet.Id}|{At(11):yyyy-MM-ddTHH:mm}" };
        var result = await controller.Reschedule(appointment.Id, input);

        Assert.Equal(nameof(AppointmentsController.Details), Assert.IsType<RedirectToActionResult>(result).ActionName);
        await using var check = database.CreateContext();
        Assert.Equal(At(11), (await check.Appointments.SingleAsync(a => a.Id == appointment.Id)).StartDateTime);
    }

    [Fact]
    public async Task Member_GetsNotFound_ForAnotherMembersAppointment()
    {
        await using var db = database.CreateContext();
        var (vet, service) = await VetWithServiceAsync(db);
        var (otherOwner, _) = await MemberAsync(db, "Mehmet");
        var appointment = await TestData.AppointmentAsync(db, await TestData.PetAsync(db, otherOwner, "Karabaş"), vet, service, At(9));
        var (_, user) = await MemberAsync(db, "Ayşe");
        var controller = ControllerFor(db, user, AppRoles.Member);

        Assert.IsType<NotFoundResult>(await controller.Edit(appointment.Id, Monday, null));
        var input = new AppointmentEditViewModel { Date = Monday, Slot = $"{vet.Id}|{At(11):yyyy-MM-ddTHH:mm}" };
        Assert.IsType<NotFoundResult>(await controller.Reschedule(appointment.Id, input));

        await using var check = database.CreateContext();
        Assert.Equal(At(9), (await check.Appointments.SingleAsync(a => a.Id == appointment.Id)).StartDateTime);
    }

    /// <summary>TempData without cookies or session: the tests read the messages from the dictionary.</summary>
    private sealed class NoTempDataStore : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
}
