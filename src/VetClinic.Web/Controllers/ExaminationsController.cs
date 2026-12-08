using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;
using VetClinic.Web.Services;

namespace VetClinic.Web.Controllers;

/// <summary>
/// Examination records. The veterinarian of an appointment writes the record after the visit
/// (this also marks the appointment as completed). Members can read the records of their own pets.
/// </summary>
[Authorize]
public class ExaminationsController(
    VetClinicDbContext db,
    CurrentUserService currentUserService,
    PetService petService) : Controller
{
    public async Task<IActionResult> Index(string? search)
    {
        var user = await currentUserService.GetAsync(User);
        var query = VisibleExaminations(user);

        if (!string.IsNullOrWhiteSpace(search))
        {
            search = search.Trim();
            query = query.Where(e => e.Pet.Name.Contains(search) || (e.Diagnosis != null && e.Diagnosis.Contains(search)));
        }
        ViewData["Search"] = search;

        var rows = await query
            .OrderByDescending(e => e.ExaminationDate)
            .Take(200)
            .Select(e => new ExaminationRowViewModel
            {
                Id = e.Id,
                ExaminationDate = e.ExaminationDate,
                PetName = e.Pet.Name,
                VeterinarianName = e.Veterinarian.FirstName + " " + e.Veterinarian.LastName,
                Complaint = e.Complaint,
                Diagnosis = e.Diagnosis,
                Treatment = e.Treatment
            })
            .ToListAsync();

        return View(rows);
    }

    public async Task<IActionResult> Details(int id)
    {
        var user = await currentUserService.GetAsync(User);
        var model = await VisibleExaminations(user)
            .Where(e => e.Id == id)
            .Select(e => new ExaminationDetailsViewModel
            {
                Id = e.Id,
                AppointmentId = e.AppointmentId,
                PetId = e.PetId,
                PetName = e.Pet.Name,
                OwnerName = e.Pet.Owner.FirstName + " " + e.Pet.Owner.LastName,
                VeterinarianId = e.VeterinarianId,
                VeterinarianName = e.Veterinarian.FirstName + " " + e.Veterinarian.LastName,
                ServiceName = e.Appointment != null ? e.Appointment.ServiceNameSnapshot : null,
                ExaminationDate = e.ExaminationDate,
                Complaint = e.Complaint,
                Diagnosis = e.Diagnosis,
                Treatment = e.Treatment,
                Prescription = e.Prescription,
                WeightKg = e.WeightKg,
                Temperature = e.Temperature,
                Notes = e.Notes
            })
            .FirstOrDefaultAsync();

        if (model == null)
            return NotFound();

        model.CanEdit = user.IsAdmin || (user.IsVeterinarian && model.VeterinarianId == user.VeterinarianId);
        model.CanDelete = user.IsAdmin;
        return View(model);
    }

    [HttpGet]
    [Authorize(Roles = AppRoles.Veterinarian)]
    public async Task<IActionResult> Create(int appointmentId)
    {
        var user = await currentUserService.GetAsync(User);
        var appointment = await FindAppointmentForNewRecordAsync(user, appointmentId);
        if (appointment == null)
            return NotFound();
        if (appointment.ExaminationRecord != null)
            return RedirectToAction(nameof(Details), new { id = appointment.ExaminationRecord.Id });

        var model = new ExaminationFormViewModel { AppointmentId = appointmentId, WeightKg = appointment.Pet.WeightKg };
        FillDisplay(model, appointment);
        return View("Form", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = AppRoles.Veterinarian)]
    public async Task<IActionResult> Create(ExaminationFormViewModel model)
    {
        var user = await currentUserService.GetAsync(User);
        var appointment = await FindAppointmentForNewRecordAsync(user, model.AppointmentId);
        if (appointment == null)
            return NotFound();
        if (appointment.ExaminationRecord != null)
        {
            TempData["Error"] = "Bu randevu için muayene kaydı zaten var.";
            return RedirectToAction(nameof(Details), new { id = appointment.ExaminationRecord.Id });
        }

        if (!ModelState.IsValid)
        {
            FillDisplay(model, appointment);
            return View("Form", model);
        }

        var record = new ExaminationRecord
        {
            AppointmentId = appointment.Id,
            PetId = appointment.PetId,
            VeterinarianId = appointment.VeterinarianId,
            ExaminationDate = appointment.StartDateTime,
            CreatedAt = DateTime.Now
        };
        CopyFormToRecord(model, record);
        db.ExaminationRecords.Add(record);

        // Writing the record closes the visit; the measured weight becomes the pet's current weight.
        if (appointment.Status == AppointmentStatus.Approved)
        {
            appointment.Status = AppointmentStatus.Completed;
            appointment.StatusChangedAt = DateTime.Now;
            appointment.StatusChangedByUserId = user.UserId;
        }
        if (model.WeightKg.HasValue)
            appointment.Pet.WeightKg = model.WeightKg.Value;

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // The unique index on AppointmentId stops a second record created at the same moment.
            TempData["Error"] = "Bu randevu için muayene kaydı zaten oluşturulmuş.";
            return RedirectToAction("Details", "Appointments", new { id = appointment.Id });
        }

        TempData["Success"] = "Muayene kaydı oluşturuldu ve randevu tamamlandı.";
        return RedirectToAction(nameof(Details), new { id = record.Id });
    }

    [HttpGet]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Veterinarian)]
    public async Task<IActionResult> Edit(int id)
    {
        var user = await currentUserService.GetAsync(User);
        var record = await FindEditableAsync(user, id);
        if (record == null)
            return NotFound();

        var model = new ExaminationFormViewModel
        {
            Id = record.Id,
            AppointmentId = record.AppointmentId ?? 0,
            Complaint = record.Complaint,
            Diagnosis = record.Diagnosis,
            Treatment = record.Treatment,
            Prescription = record.Prescription,
            WeightKg = record.WeightKg,
            Temperature = record.Temperature,
            Notes = record.Notes,
            PetName = record.Pet.Name,
            ServiceName = record.Appointment?.ServiceNameSnapshot ?? "",
            AppointmentStart = record.ExaminationDate
        };
        return View("Form", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Veterinarian)]
    public async Task<IActionResult> Edit(int id, ExaminationFormViewModel model)
    {
        var user = await currentUserService.GetAsync(User);
        var record = await FindEditableAsync(user, id);
        if (record == null)
            return NotFound();

        if (!ModelState.IsValid)
        {
            model.Id = id;
            model.PetName = record.Pet.Name;
            model.ServiceName = record.Appointment?.ServiceNameSnapshot ?? "";
            model.AppointmentStart = record.ExaminationDate;
            return View("Form", model);
        }

        CopyFormToRecord(model, record);
        await db.SaveChangesAsync();

        TempData["Success"] = "Muayene kaydı güncellendi.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var record = await db.ExaminationRecords.Include(e => e.Pet).FirstOrDefaultAsync(e => e.Id == id);
        if (record == null)
            return NotFound();

        ViewData["BlockedReason"] = await db.Vaccinations.AnyAsync(v => v.ExaminationRecordId == id)
            ? "Bu muayeneye bağlı aşı kayıtları var."
            : null;
        return View(record);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var record = await db.ExaminationRecords.FindAsync(id);
        if (record == null)
            return NotFound();
        if (await db.Vaccinations.AnyAsync(v => v.ExaminationRecordId == id))
        {
            TempData["Error"] = "Bu muayeneye bağlı aşı kayıtları olduğu için silinemez.";
            return RedirectToAction(nameof(Details), new { id });
        }

        db.ExaminationRecords.Remove(record);
        await db.SaveChangesAsync();

        TempData["Success"] = "Muayene kaydı silindi.";
        return RedirectToAction("Details", "Pets", new { id = record.PetId });
    }

    /// <summary>Admin: all. Veterinarian: records of pets he/she treats. Member: records of own pets.</summary>
    private IQueryable<ExaminationRecord> VisibleExaminations(CurrentUser user)
    {
        var visiblePetIds = petService.VisiblePets(user).Select(p => p.Id);
        return db.ExaminationRecords.Where(e => visiblePetIds.Contains(e.PetId));
    }

    /// <summary>Only the appointment's own veterinarian, after the visit has started, for Approved/Completed visits.</summary>
    private async Task<Appointment?> FindAppointmentForNewRecordAsync(CurrentUser user, int appointmentId)
    {
        if (!user.IsVeterinarian)
            return null;

        var now = DateTime.Now;
        return await db.Appointments
            .Include(a => a.Pet)
            .Include(a => a.ExaminationRecord)
            .FirstOrDefaultAsync(a => a.Id == appointmentId
                                      && a.VeterinarianId == user.VeterinarianId
                                      && a.StartDateTime <= now
                                      && (a.Status == AppointmentStatus.Approved || a.Status == AppointmentStatus.Completed));
    }

    private async Task<ExaminationRecord?> FindEditableAsync(CurrentUser user, int id)
    {
        var record = await db.ExaminationRecords
            .Include(e => e.Pet)
            .Include(e => e.Appointment)
            .FirstOrDefaultAsync(e => e.Id == id);
        if (record == null)
            return null;
        return user.IsAdmin || (user.IsVeterinarian && record.VeterinarianId == user.VeterinarianId) ? record : null;
    }

    private static void FillDisplay(ExaminationFormViewModel model, Appointment appointment)
    {
        model.PetName = appointment.Pet.Name;
        model.ServiceName = appointment.ServiceNameSnapshot;
        model.AppointmentStart = appointment.StartDateTime;
    }

    private static void CopyFormToRecord(ExaminationFormViewModel model, ExaminationRecord record)
    {
        record.Complaint = model.Complaint?.Trim();
        record.Diagnosis = model.Diagnosis?.Trim();
        record.Treatment = model.Treatment?.Trim();
        record.Prescription = model.Prescription?.Trim();
        record.WeightKg = model.WeightKg;
        record.Temperature = model.Temperature;
        record.Notes = model.Notes?.Trim();
    }
}
