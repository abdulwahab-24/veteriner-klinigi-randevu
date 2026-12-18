using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;
using VetClinic.Web.Services;

namespace VetClinic.Web.Controllers;

/// <summary>
/// "Çalışma Saatlerim": the signed-in veterinarian's own weekly working hours next to the clinic's
/// opening hours, their upcoming time off, specialties and services. The signed-in identity determines
/// access, so one veterinarian cannot open another's schedule.
/// </summary>
[Authorize(Roles = AppRoles.Veterinarian)]
public class MyScheduleController(VetClinicDbContext db, CurrentUserService currentUserService,
    AppointmentService appointmentService) : ScheduleControllerBase(appointmentService)
{
    protected override VetClinicDbContext Db => db;
    protected override async Task<bool> CanManageAsync(int id)
    {
        var user = await currentUserService.GetAsync(User);
        return user.IsVeterinarian && user.VeterinarianId == id;
    }

    protected override IActionResult SchedulePage(int id) => RedirectToAction(nameof(Index));

    private static readonly DayOfWeek[] MondayFirst =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
    ];

    public async Task<IActionResult> Index()
    {
        var currentUser = await currentUserService.GetAsync(User);
        if (!currentUser.IsVeterinarian)
            return RedirectToAction("Index", "Dashboard"); // e.g. a deactivated veterinarian: shows "no profile"

        var vetId = currentUser.VeterinarianId!.Value;

        var model = await db.Veterinarians
            .Where(v => v.Id == vetId)
            .Select(v => new MyScheduleViewModel
            {
                FullName = v.FirstName + " " + v.LastName,
                Specialties = v.Specialties.Select(s => s.Specialty.Name).OrderBy(n => n).ToList(),
                Services = v.Services.Select(s => s.Service.Name).OrderBy(n => n).ToList()
            })
            .FirstAsync();

        var availabilities = await db.VeterinarianAvailabilities
            .Where(a => a.VeterinarianId == vetId)
            .OrderBy(a => a.StartTime)
            .ToListAsync();
        var clinicHours = await db.ClinicWorkingHours.ToListAsync();

        foreach (var day in MondayFirst)
        {
            // Same rule as booking (AppointmentService): a day without a row counts as closed.
            var clinic = clinicHours.FirstOrDefault(h => h.DayOfWeek == day);
            var isOpen = clinic is { IsClosed: false };
            model.Days.Add(new MyScheduleDayViewModel
            {
                DayOfWeek = day,
                ClinicOpen = isOpen ? clinic!.OpenTime : null,
                ClinicClose = isOpen ? clinic!.CloseTime : null,
                WorkingHours = availabilities
                    .Where(a => a.DayOfWeek == day)
                    .Select(a => new TimeRangeViewModel(a.StartTime, a.EndTime))
                    .ToList()
            });
        }

        model.Schedule.Id = vetId;
        model.Schedule.Availabilities = availabilities;
        model.Schedule.TimeOffs = await db.VeterinarianTimeOffs
            .Where(t => t.VeterinarianId == vetId && t.EndDateTime >= DateTime.Now)
            .OrderBy(t => t.StartDateTime).ToListAsync();
        model.TimeOffs = model.Schedule.TimeOffs
            .Select(t => new TimeOffRowViewModel(t.StartDateTime, t.EndDateTime, t.Reason)).ToList();
        return View(model);
    }
}
