using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Controllers;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;
using VetClinic.Web.Services;

namespace VetClinic.Tests.Controllers;

/// <summary>
/// "Çalışma Saatlerim": a veterinarian sees their own weekly hours, the clinic's hours, upcoming
/// time off, specialties and services, and never another veterinarian's schedule.
/// Runs against a temporary SQL Server database created from the migrations.
/// </summary>
public class MyScheduleTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static MyScheduleController ControllerFor(VetClinicDbContext db, string userId) =>
        new(db, new CurrentUserService(db), new AppointmentService(db))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ClaimTypes.Role, AppRoles.Veterinarian)], "Test"))
                }
            }
        };

    /// <summary>Monday to Friday 09:00-18:00, Sunday closed, Saturday without a row (counts as closed).</summary>
    private static async Task EnsureClinicHoursAsync(VetClinicDbContext db)
    {
        if (await db.ClinicWorkingHours.AnyAsync())
            return;
        foreach (var day in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday })
            db.ClinicWorkingHours.Add(new ClinicWorkingHour { DayOfWeek = day, OpenTime = new(9, 0), CloseTime = new(18, 0) });
        db.ClinicWorkingHours.Add(new ClinicWorkingHour { DayOfWeek = DayOfWeek.Sunday, IsClosed = true });
        await db.SaveChangesAsync();
    }

    private static async Task<MyScheduleViewModel> ScheduleAsync(VetClinicDbContext db, Veterinarian vet)
    {
        var result = await ControllerFor(db, vet.UserId).Index();
        return Assert.IsType<MyScheduleViewModel>(Assert.IsType<ViewResult>(result).Model);
    }

    [Fact]
    public async Task ShowsOwnWeeklyHoursNextToClinicHours_MondayFirst()
    {
        await using var db = database.CreateContext();
        await EnsureClinicHoursAsync(db);
        var vet = await TestData.VeterinarianAsync(db, "Ali");
        db.VeterinarianAvailabilities.AddRange(
            new VeterinarianAvailability { VeterinarianId = vet.Id, DayOfWeek = DayOfWeek.Monday, StartTime = new(13, 0), EndTime = new(17, 0) },
            new VeterinarianAvailability { VeterinarianId = vet.Id, DayOfWeek = DayOfWeek.Monday, StartTime = new(9, 0), EndTime = new(12, 0) },
            new VeterinarianAvailability { VeterinarianId = vet.Id, DayOfWeek = DayOfWeek.Saturday, StartTime = new(10, 0), EndTime = new(14, 0) });
        await db.SaveChangesAsync();

        var model = await ScheduleAsync(db, vet);

        Assert.Equal("Ali Hekim", model.FullName);
        Assert.True(model.HasWorkingHours);
        Assert.Equal(
            [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday],
            model.Days.Select(d => d.DayOfWeek));

        var monday = model.Days[0];
        Assert.True(monday.ClinicIsOpen);
        Assert.Equal(new TimeOnly(9, 0), monday.ClinicOpen);
        Assert.Equal(new TimeOnly(18, 0), monday.ClinicClose);
        Assert.Equal(
            [new TimeRangeViewModel(new(9, 0), new(12, 0)), new TimeRangeViewModel(new(13, 0), new(17, 0))],
            monday.WorkingHours);

        Assert.Empty(model.Days[1].WorkingHours);

        var saturday = model.Days[5];
        Assert.False(saturday.ClinicIsOpen); // no clinic row: closed, as in booking
        Assert.Single(saturday.WorkingHours);
        Assert.False(model.Days[6].ClinicIsOpen); // Sunday marked closed
    }

    [Fact]
    public async Task ShowsOnlyOwnDataAndUpcomingTimeOff()
    {
        await using var db = database.CreateContext();
        await EnsureClinicHoursAsync(db);
        var vet = await TestData.VeterinarianAsync(db, "Ayşe");
        var other = await TestData.VeterinarianAsync(db, "Mehmet");

        var specialty = new Specialty { Name = "Dermatoloji " + Guid.NewGuid().ToString("N")[..6] };
        db.Specialties.Add(specialty);
        var service = await TestData.ServiceAsync(db, "Hizmet " + Guid.NewGuid().ToString("N")[..6]);
        await db.SaveChangesAsync();
        db.VeterinarianSpecialties.Add(new VeterinarianSpecialty { VeterinarianId = vet.Id, SpecialtyId = specialty.Id });
        db.VeterinarianClinicServices.Add(new VeterinarianClinicService { VeterinarianId = vet.Id, ServiceId = service.Id });

        db.VeterinarianAvailabilities.Add(new VeterinarianAvailability
            { VeterinarianId = other.Id, DayOfWeek = DayOfWeek.Tuesday, StartTime = new(9, 0), EndTime = new(17, 0) });
        db.VeterinarianTimeOffs.AddRange(
            new VeterinarianTimeOff { VeterinarianId = vet.Id, StartDateTime = DateTime.Today.AddDays(10), EndDateTime = DateTime.Today.AddDays(12), Reason = "Kongre" },
            new VeterinarianTimeOff { VeterinarianId = vet.Id, StartDateTime = DateTime.Today.AddDays(3), EndDateTime = DateTime.Today.AddDays(4) },
            new VeterinarianTimeOff { VeterinarianId = vet.Id, StartDateTime = DateTime.Today.AddDays(-10), EndDateTime = DateTime.Today.AddDays(-8), Reason = "Geçmiş" },
            new VeterinarianTimeOff { VeterinarianId = other.Id, StartDateTime = DateTime.Today.AddDays(5), EndDateTime = DateTime.Today.AddDays(6), Reason = "Başkası" });
        await db.SaveChangesAsync();

        var model = await ScheduleAsync(db, vet);

        Assert.False(model.HasWorkingHours); // the other veterinarian's Tuesday hours are not shown
        Assert.Equal([specialty.Name], model.Specialties);
        Assert.Equal([service.Name], model.Services);
        Assert.Equal(
            [DateTime.Today.AddDays(3), DateTime.Today.AddDays(10)],
            model.TimeOffs.Select(t => t.Start));
        Assert.Equal("Kongre", model.TimeOffs[1].Reason);
    }

    [Fact]
    public async Task DeactivatedVeterinarian_IsSentToDashboard()
    {
        await using var db = database.CreateContext();
        var vet = await TestData.VeterinarianAsync(db, "Pasif");
        vet.IsActive = false;
        await db.SaveChangesAsync();

        var result = await ControllerFor(db, vet.UserId).Index();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Dashboard", redirect.ControllerName);
        Assert.Equal("Index", redirect.ActionName);
    }

    [Fact]
    public void Page_IsForVeterinariansOnly()
    {
        var authorize = typeof(MyScheduleController).GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(AppRoles.Veterinarian, authorize.Roles);
        // No id parameter: the schedule always belongs to the signed-in veterinarian.
        Assert.Empty(typeof(MyScheduleController).GetMethod(nameof(MyScheduleController.Index))!.GetParameters());
    }
}
