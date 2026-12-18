using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;

namespace VetClinic.Web.Controllers;

/// <summary>The clinic's weekly opening hours (one row per day). Admin only.</summary>
[Authorize(Roles = AppRoles.Admin)]
public class WorkingHoursController(VetClinicDbContext db) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var hours = await db.ClinicWorkingHours
            .Select(h => new WorkingHourFormViewModel
            {
                Id = h.Id,
                DayOfWeek = h.DayOfWeek,
                OpenTime = h.OpenTime,
                CloseTime = h.CloseTime,
                IsClosed = h.IsClosed
            })
            .ToListAsync();

        return View(SortMondayFirst(hours));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(List<WorkingHourFormViewModel> hours)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var days = await db.ClinicWorkingHours.ToDictionaryAsync(h => h.Id);
        if (hours.Count != days.Count || hours.Select(h => h.Id).Distinct().Count() != days.Count ||
            hours.Any(h => !days.TryGetValue(h.Id, out var day) || day.DayOfWeek != h.DayOfWeek))
            return BadRequest();

        var visits = await db.Appointments
            .Where(a => a.EndDateTime > DateTime.Now &&
                (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Approved))
            .Select(a => new { a.StartDateTime, a.EndDateTime }).ToListAsync();
        for (var i = 0; i < hours.Count; i++)
        {
            if (!hours[i].IsClosed && hours[i].OpenTime >= hours[i].CloseTime)
                ModelState.AddModelError($"[{i}].CloseTime", "Kapanış saati açılış saatinden sonra olmalıdır.");
            else if (visits.Any(a => a.StartDateTime.DayOfWeek == hours[i].DayOfWeek &&
                (hours[i].IsClosed || TimeOnly.FromDateTime(a.StartDateTime) < hours[i].OpenTime ||
                 TimeOnly.FromDateTime(a.EndDateTime) > hours[i].CloseTime)))
                ModelState.AddModelError($"[{i}].CloseTime", "Bekleyen veya onaylı bir randevu yeni çalışma saatlerinin dışında kalıyor.");
        }

        if (!ModelState.IsValid)
            return View(SortMondayFirst(hours));

        foreach (var input in hours)
        {
            var row = days[input.Id];

            row.IsClosed = input.IsClosed;
            row.OpenTime = input.IsClosed ? TimeOnly.MinValue : input.OpenTime;
            row.CloseTime = input.IsClosed ? TimeOnly.MinValue : input.CloseTime;
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Success"] = "Çalışma saatleri kaydedildi.";
        return RedirectToAction(nameof(Index));
    }

    private static List<WorkingHourFormViewModel> SortMondayFirst(List<WorkingHourFormViewModel> hours) =>
        hours.OrderBy(h => h.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)h.DayOfWeek).ToList();
}
