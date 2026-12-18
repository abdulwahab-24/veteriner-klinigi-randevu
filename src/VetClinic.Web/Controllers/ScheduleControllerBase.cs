using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;
using VetClinic.Web.Services;

namespace VetClinic.Web.Controllers;

public abstract class ScheduleControllerBase(AppointmentService appointmentService) : Controller
{
    protected abstract VetClinicDbContext Db { get; }
    protected abstract Task<bool> CanManageAsync(int id);
    protected abstract IActionResult SchedulePage(int id);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddAvailability(int id, [Bind(Prefix = "NewAvailability")] AvailabilityFormViewModel input)
    {
        if (!await CanManageAsync(id))
            return Forbid();

        if (!await Db.Veterinarians.AnyAsync(v => v.Id == id))
            return NotFound();

        await using var transaction = await Db.Database.BeginTransactionAsync();
        await appointmentService.LockAsync($"vet-{id}");
        var error = ModelState.IsValid ? await ValidateAvailabilityAsync(id, input) : "Geçerli bir gün ve saat girin.";
        if (error != null)
        {
            TempData["Error"] = error;
            return SchedulePage(id);
        }

        Db.VeterinarianAvailabilities.Add(new VeterinarianAvailability
        {
            VeterinarianId = id,
            DayOfWeek = input.DayOfWeek,
            StartTime = input.StartTime,
            EndTime = input.EndTime
        });
        await Db.SaveChangesAsync();
        await transaction.CommitAsync();

        TempData["Success"] = "Çalışma saati eklendi.";
        return SchedulePage(id);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteAvailability(int id, int availabilityId)
    {
        if (!await CanManageAsync(id))
            return Forbid();

        await using var transaction = await Db.Database.BeginTransactionAsync();
        await appointmentService.LockAsync($"vet-{id}");
        var row = await Db.VeterinarianAvailabilities.FirstOrDefaultAsync(a => a.Id == availabilityId && a.VeterinarianId == id);
        if (row == null)
            return NotFound();

        var upcoming = await Db.Appointments
            .Where(a => a.VeterinarianId == id && a.EndDateTime > DateTime.Now &&
                (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Approved))
            .Select(a => a.StartDateTime).ToListAsync();
        if (upcoming.Any(start => start.DayOfWeek == row.DayOfWeek &&
            TimeOnly.FromDateTime(start).IsBetween(row.StartTime, row.EndTime)))
        {
            TempData["Error"] = "Bu aralıkta bekleyen veya onaylı randevu var.";
            return SchedulePage(id);
        }

        Db.VeterinarianAvailabilities.Remove(row);
        await Db.SaveChangesAsync();
        await transaction.CommitAsync();

        TempData["Success"] = "Çalışma saati silindi.";
        return SchedulePage(id);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddTimeOff(int id, [Bind(Prefix = "NewTimeOff")] TimeOffFormViewModel input)
    {
        if (!await CanManageAsync(id))
            return Forbid();

        if (!await Db.Veterinarians.AnyAsync(v => v.Id == id))
            return NotFound();

        // Same lock as booking: no appointment can be booked for this vet while the time off is checked and saved.
        await using var transaction = await Db.Database.BeginTransactionAsync();
        await appointmentService.LockAsync($"vet-{id}");

        string? error = null;
        if (!ModelState.IsValid || input.StartDateTime == null || input.EndDateTime == null)
            error = "İzin başlangıç ve bitiş zamanlarını girin.";
        else if (input.StartDateTime >= input.EndDateTime)
            error = "İzin bitişi başlangıçtan sonra olmalıdır.";
        else if (input.EndDateTime <= DateTime.Now)
            error = "Geçmiş bir tarih için izin eklenemez.";
        else if (await Db.VeterinarianTimeOffs.AnyAsync(t => t.VeterinarianId == id &&
                     t.StartDateTime < input.EndDateTime && input.StartDateTime < t.EndDateTime))
            error = "Bu aralık mevcut bir izinle çakışıyor.";
        else
        {
            // Time off may not hide appointments that are already pending or approved.
            var conflicts = await Db.Appointments.CountAsync(a =>
                a.VeterinarianId == id
                && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Approved)
                && a.StartDateTime < input.EndDateTime && input.StartDateTime < a.EndDateTime);
            if (conflicts > 0)
                error = $"Bu aralıkta {conflicts} bekleyen/onaylı randevu var. Önce bu randevuları reddedin veya iptal edin.";
        }

        if (error != null)
        {
            TempData["Error"] = error;
            return SchedulePage(id);
        }

        Db.VeterinarianTimeOffs.Add(new VeterinarianTimeOff
        {
            VeterinarianId = id,
            StartDateTime = input.StartDateTime!.Value,
            EndDateTime = input.EndDateTime!.Value,
            Reason = input.Reason?.Trim()
        });
        await Db.SaveChangesAsync();
        await transaction.CommitAsync();

        TempData["Success"] = "İzin kaydedildi. Bu aralıkta randevu alınamaz.";
        return SchedulePage(id);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteTimeOff(int id, int timeOffId)
    {
        if (!await CanManageAsync(id))
            return Forbid();

        var row = await Db.VeterinarianTimeOffs.FirstOrDefaultAsync(t => t.Id == timeOffId && t.VeterinarianId == id);
        if (row == null)
            return NotFound();

        Db.VeterinarianTimeOffs.Remove(row);
        await Db.SaveChangesAsync();

        TempData["Success"] = "İzin silindi.";
        return SchedulePage(id);
    }

    /// <summary>Availability must be inside the clinic's opening hours and must not overlap another block.</summary>
    private async Task<string?> ValidateAvailabilityAsync(int vetId, AvailabilityFormViewModel input)
    {
        if (input.StartTime >= input.EndTime)
            return "Bitiş saati başlangıç saatinden sonra olmalıdır.";

        var clinicDay = await Db.ClinicWorkingHours.FirstOrDefaultAsync(h => h.DayOfWeek == input.DayOfWeek);
        if (clinicDay == null || clinicDay.IsClosed)
            return "Klinik bu gün kapalı.";
        if (input.StartTime < clinicDay.OpenTime || input.EndTime > clinicDay.CloseTime)
            return $"Saatler kliniğin çalışma saatleri ({clinicDay.OpenTime:HH\\:mm}-{clinicDay.CloseTime:HH\\:mm}) içinde olmalıdır.";

        var overlaps = await Db.VeterinarianAvailabilities.AnyAsync(a =>
            a.VeterinarianId == vetId && a.DayOfWeek == input.DayOfWeek
            && a.StartTime < input.EndTime && input.StartTime < a.EndTime);
        if (overlaps)
            return "Bu saatler aynı gündeki başka bir çalışma aralığıyla çakışıyor.";

        return null;
    }
}
