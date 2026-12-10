using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Infrastructure;
using VetClinic.Web.Models.Dtos;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;
using VetClinic.Web.Services;

namespace VetClinic.Web.Controllers;

/// <summary>
/// Appointment list, booking and the approval workflow.
/// Members book for their own pets, the Admin may book for any pet; veterinarians approve or reject
/// their own appointments. Rules live in AppointmentService.
/// </summary>
[Authorize]
public class AppointmentsController(
    VetClinicDbContext db,
    CurrentUserService currentUserService,
    PetService petService,
    AppointmentService appointmentService) : Controller
{
    public async Task<IActionResult> Index(AppointmentStatus? status, string period = "upcoming")
    {
        var user = await currentUserService.GetAsync(User);
        var query = appointmentService.VisibleAppointments(user);

        if (status.HasValue)
            query = query.Where(a => a.Status == status);

        var today = DateTime.Today;
        query = period switch
        {
            "upcoming" => query.Where(a => a.StartDateTime >= today).OrderBy(a => a.StartDateTime),
            "past" => query.Where(a => a.StartDateTime < today).OrderByDescending(a => a.StartDateTime),
            _ => query.OrderByDescending(a => a.StartDateTime)
        };

        ViewData["Status"] = status;
        ViewData["Period"] = period;
        ViewData["ShowOwner"] = !user.IsMember;
        ViewData["ShowVeterinarian"] = !user.IsVeterinarian;
        ViewData["CanBook"] = user.IsAdmin || user.IsMember;
        ViewData["PendingCount"] = await appointmentService.VisibleAppointments(user)
            .CountAsync(a => a.Status == AppointmentStatus.Pending && a.StartDateTime > DateTime.Now);

        var rows = await AppointmentQueries.ToRows(query.Take(200)).ToListAsync();
        return View(rows);
    }

    public async Task<IActionResult> Details(int id)
    {
        var user = await currentUserService.GetAsync(User);
        var model = await appointmentService.VisibleAppointments(user)
            .Where(a => a.Id == id)
            .Select(a => new AppointmentDetailsViewModel
            {
                Id = a.Id,
                PetId = a.PetId,
                PetName = a.Pet.Name,
                Species = a.Pet.Species,
                OwnerId = a.Pet.OwnerId,
                OwnerName = a.Pet.Owner.FirstName + " " + a.Pet.Owner.LastName,
                OwnerPhone = a.Pet.Owner.Phone,
                VeterinarianId = a.VeterinarianId,
                VeterinarianName = a.Veterinarian.FirstName + " " + a.Veterinarian.LastName,
                ServiceName = a.ServiceNameSnapshot,
                DurationMinutes = a.ServiceDurationMinutesSnapshot,
                Price = a.ServicePriceSnapshot,
                StartDateTime = a.StartDateTime,
                EndDateTime = a.EndDateTime,
                Status = a.Status,
                Notes = a.Notes,
                StatusReason = a.StatusReason,
                CreatedAt = a.CreatedAt,
                CreatedByName = a.CreatedByUser.FullName,
                StatusChangedAt = a.StatusChangedAt,
                StatusChangedByName = a.StatusChangedByUser != null ? a.StatusChangedByUser.FullName : null,
                ExaminationId = a.ExaminationRecord != null ? a.ExaminationRecord.Id : null
            })
            .FirstOrDefaultAsync();

        if (model == null)
            return NotFound();

        var appointment = new Appointment
        {
            VeterinarianId = model.VeterinarianId,
            StartDateTime = model.StartDateTime,
            Status = model.Status
        };
        model.Permissions = AppointmentService.GetPermissions(user, appointment, model.OwnerId);
        if (model.ExaminationId != null)
            model.Permissions = model.Permissions with { CanAddExamination = false };
        return View(model);
    }

    // ----- Booking -----

    [HttpGet]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Member)]
    public async Task<IActionResult> Create([FromQuery] AppointmentCreateViewModel model)
    {
        var user = await currentUserService.GetAsync(User);
        ModelState.Clear(); // step 1 only searches; nothing is validated yet

        model.Date ??= DateOnly.FromDateTime(DateTime.Today.AddDays(1));
        if (model.PetId != null && model.ServiceId != null)
        {
            if (await FindBookablePetAsync(user, model.PetId.Value) == null)
                return NotFound();
            await SearchAsync(model);
        }

        await LoadListsAsync(user, model);
        return View(model);
    }

    [HttpPost, ActionName("Create")]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Member)]
    public async Task<IActionResult> Book(AppointmentCreateViewModel model)
    {
        var user = await currentUserService.GetAsync(User);

        // The pet must belong to the member (or any pet for the Admin) - the posted id is not trusted.
        if (model.PetId != null && await FindBookablePetAsync(user, model.PetId.Value) == null)
            return NotFound();

        if (ModelState.IsValid)
        {
            if (!TryParseSlot(model.Slot, out var veterinarianId, out var start))
            {
                ModelState.AddModelError(nameof(model.Slot), "Geçersiz saat seçimi.");
            }
            else
            {
                var result = await appointmentService.BookAsync(
                    new BookingRequest(model.PetId!.Value, model.ServiceId!.Value, veterinarianId, start, model.Notes), user.UserId);

                if (result.Success)
                {
                    TempData["Success"] = "Randevu talebiniz alındı. Hekim onayladığında durum \"Onaylandı\" olarak görünecek.";
                    return RedirectToAction(nameof(Details), new { id = result.AppointmentId });
                }
                ModelState.AddModelError(string.Empty, result.Error!);
            }
        }

        // Show the (refreshed) free slots again so the user can pick another one.
        if (model.PetId != null && model.ServiceId != null && model.Date != null)
            await SearchAsync(model);
        model.Slot = null;
        await LoadListsAsync(user, model);
        return View(nameof(Create), model);
    }

    // ----- Status workflow -----

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Approve(int id) =>
        ChangeStatusAsync(id, AppointmentStatus.Approved, null, "Randevu onaylandı.");

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Reject(int id, AppointmentStatusInput input) =>
        ChangeStatusAsync(id, AppointmentStatus.Rejected, input.Reason, "Randevu reddedildi.");

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Cancel(int id, AppointmentStatusInput input) =>
        ChangeStatusAsync(id, AppointmentStatus.Cancelled, input.Reason, "Randevu iptal edildi.");

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Complete(int id) =>
        ChangeStatusAsync(id, AppointmentStatus.Completed, null, "Randevu tamamlandı olarak işaretlendi.");

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> NoShow(int id) =>
        ChangeStatusAsync(id, AppointmentStatus.NoShow, null, "Randevu \"Gelmedi\" olarak işaretlendi.");

    private async Task<IActionResult> ChangeStatusAsync(int id, AppointmentStatus status, string? reason, string successMessage)
    {
        var user = await currentUserService.GetAsync(User);
        if (!await appointmentService.VisibleAppointments(user).AnyAsync(a => a.Id == id))
            return NotFound();

        var error = await appointmentService.ChangeStatusAsync(user, id, status, reason);
        if (error == null)
            TempData["Success"] = successMessage;
        else
            TempData["Error"] = error;

        return RedirectToAction(nameof(Details), new { id });
    }

    // ----- Delete (Admin only) -----

    [HttpGet]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var appointment = await db.Appointments
            .Where(a => a.Id == id)
            .Select(a => new { a.Id, PetName = a.Pet.Name, a.ServiceNameSnapshot, a.StartDateTime })
            .FirstOrDefaultAsync();
        if (appointment == null)
            return NotFound();

        var name = $"{appointment.PetName} - {appointment.ServiceNameSnapshot} - {Display.DateAndTime(appointment.StartDateTime)}";
        return View(new DeleteConfirmViewModel(appointment.Id, name, await appointmentService.GetDeleteBlockedReasonAsync(id)));
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        switch (await appointmentService.DeleteAsync(id))
        {
            case AppointmentDeleteResult.NotFound:
                return NotFound();
            case AppointmentDeleteResult.HasExamination:
                TempData["Error"] = AppointmentService.DeleteBlockedByExamination;
                return RedirectToAction(nameof(Details), new { id });
            default:
                TempData["Success"] = "Randevu silindi.";
                return RedirectToAction(nameof(Index));
        }
    }

    // ----- Helpers -----

    /// <summary>Admin: any active pet. Member: own active pets. Others: none.</summary>
    private async Task<Pet?> FindBookablePetAsync(CurrentUser user, int petId)
    {
        if (!user.IsAdmin && !user.IsMember)
            return null;
        var pet = await petService.FindVisibleAsync(user, petId);
        return pet is { IsActive: true } ? pet : null;
    }

    private async Task SearchAsync(AppointmentCreateViewModel model)
    {
        model.Searched = true;
        var vets = await appointmentService.GetAvailableVeterinariansAsync(model.ServiceId!.Value, model.Date!.Value, model.PetId);
        if (model.VeterinarianId != null)
            vets = vets.Where(v => v.VeterinarianId == model.VeterinarianId).ToList();
        model.AvailableVeterinarians = vets;
    }

    private static bool TryParseSlot(string? slot, out int veterinarianId, out DateTime start)
    {
        veterinarianId = 0;
        start = default;
        var parts = slot?.Split('|');
        return parts is { Length: 2 }
               && int.TryParse(parts[0], out veterinarianId)
               && DateTime.TryParseExact(parts[1], "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out start);
    }

    private async Task LoadListsAsync(CurrentUser user, AppointmentCreateViewModel model)
    {
        var pets = await petService.VisiblePets(user)
            .Where(p => p.IsActive)
            .OrderBy(p => p.Name)
            .Select(p => new { p.Id, Name = user.IsAdmin ? p.Name + " (" + p.Owner.FirstName + " " + p.Owner.LastName + ")" : p.Name })
            .ToListAsync();
        ViewData["Pets"] = new SelectList(pets, "Id", "Name", model.PetId);

        model.Services = await db.ClinicServices
            .Where(s => s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new ServiceOptionViewModel(s.Id, s.Name, s.DurationMinutes, s.Price))
            .ToListAsync();

        var vets = await db.Veterinarians
            .Where(v => v.IsActive && (model.ServiceId == null || v.Services.Any(s => s.ServiceId == model.ServiceId)))
            .OrderBy(v => v.FirstName)
            .Select(v => new { v.Id, Name = v.FirstName + " " + v.LastName })
            .ToListAsync();
        ViewData["Veterinarians"] = new SelectList(vets, "Id", "Name", model.VeterinarianId);
    }
}
