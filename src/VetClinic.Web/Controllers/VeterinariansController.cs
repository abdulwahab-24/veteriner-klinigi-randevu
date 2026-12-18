using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;
using VetClinic.Web.Services;

namespace VetClinic.Web.Controllers;

/// <summary>
/// Veterinarians, their specialties, the services they offer, weekly availability and time off.
/// The Admin creates the veterinarian's login account here. Admin only.
/// </summary>
[Authorize(Roles = AppRoles.Admin)]
public class VeterinariansController(
    VetClinicDbContext db,
    UserManager<ApplicationUser> userManager,
    AppointmentService appointmentService) : ScheduleControllerBase(appointmentService)
{
    protected override VetClinicDbContext Db => db;
    protected override Task<bool> CanManageAsync(int id) => Task.FromResult(User.IsInRole(AppRoles.Admin));
    protected override IActionResult SchedulePage(int id) => RedirectToAction(nameof(Details), new { id });

    public async Task<IActionResult> Index(string? search)
    {
        var query = db.Veterinarians.AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            search = search.Trim();
            query = query.Where(v => (v.FirstName + " " + v.LastName).Contains(search) || v.LicenseNo.Contains(search));
        }

        ViewData["Search"] = search;
        var vets = await query
            .OrderBy(v => v.FirstName).ThenBy(v => v.LastName)
            .Select(v => new VeterinarianListItemViewModel
            {
                Id = v.Id,
                FullName = v.FirstName + " " + v.LastName,
                LicenseNo = v.LicenseNo,
                Phone = v.Phone,
                Email = v.User.Email!,
                Specialties = v.Specialties.Select(s => s.Specialty.Name).ToList(),
                ServiceCount = v.Services.Count,
                IsActive = v.IsActive
            })
            .ToListAsync();

        return View(vets);
    }

    public async Task<IActionResult> Details(int id)
    {
        var model = await db.Veterinarians
            .Where(v => v.Id == id)
            .Select(v => new VeterinarianDetailsViewModel
            {
                Id = v.Id,
                FullName = v.FirstName + " " + v.LastName,
                LicenseNo = v.LicenseNo,
                Phone = v.Phone,
                Email = v.User.Email!,
                IsActive = v.IsActive,
                Specialties = v.Specialties.Select(s => s.Specialty.Name).ToList(),
                Services = v.Services.Select(s => s.Service.Name).ToList()
            })
            .FirstOrDefaultAsync();

        if (model == null)
            return NotFound();

        await LoadScheduleAsync(model);
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var model = new VeterinarianFormViewModel();
        await LoadOptionsAsync(model);
        return View("Form", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(VeterinarianFormViewModel model)
    {
        if (string.IsNullOrWhiteSpace(model.Password))
            ModelState.AddModelError(nameof(model.Password), "Yeni hekim için geçici şifre zorunludur.");
        if (await db.Veterinarians.AnyAsync(v => v.LicenseNo == model.LicenseNo))
            ModelState.AddModelError(nameof(model.LicenseNo), "Bu sicil numarası başka bir hekime ait.");

        if (!ModelState.IsValid)
        {
            await LoadOptionsAsync(model);
            return View("Form", model);
        }

        // The login account and the veterinarian profile are saved together: either both or neither.
        await using var transaction = await db.Database.BeginTransactionAsync();

        var user = new ApplicationUser
        {
            UserName = model.Email,
            Email = model.Email,
            EmailConfirmed = true,
            FullName = $"{model.FirstName} {model.LastName}",
            PhoneNumber = model.Phone,
            CreatedAt = DateTime.Now
        };
        var result = await userManager.CreateAsync(user, model.Password!);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            await LoadOptionsAsync(model);
            return View("Form", model);
        }
        await userManager.AddToRoleAsync(user, AppRoles.Veterinarian);

        var vet = new Veterinarian { UserId = user.Id, CreatedAt = DateTime.Now };
        CopyFormToVeterinarian(model, vet);
        db.Veterinarians.Add(vet);
        await db.SaveChangesAsync();

        await SaveSpecialtiesAndServicesAsync(vet.Id, model);
        await transaction.CommitAsync();

        TempData["Success"] = $"Vet. Hek. {vet.FirstName} {vet.LastName} eklendi. Şimdi çalışma saatlerini tanımlayın.";
        return RedirectToAction(nameof(Details), new { id = vet.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var vet = await db.Veterinarians
            .Include(v => v.User)
            .Include(v => v.Specialties)
            .Include(v => v.Services)
            .FirstOrDefaultAsync(v => v.Id == id);
        if (vet == null)
            return NotFound();

        var model = new VeterinarianFormViewModel
        {
            Id = vet.Id,
            FirstName = vet.FirstName,
            LastName = vet.LastName,
            LicenseNo = vet.LicenseNo,
            Phone = vet.Phone,
            Email = vet.User.Email!,
            IsActive = vet.IsActive,
            SelectedSpecialtyIds = vet.Specialties.Select(s => s.SpecialtyId).ToList(),
            SelectedServiceIds = vet.Services.Select(s => s.ServiceId).ToList()
        };
        await LoadOptionsAsync(model);
        return View("Form", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, VeterinarianFormViewModel model)
    {
        var vet = await db.Veterinarians.Include(v => v.User).FirstOrDefaultAsync(v => v.Id == id);
        if (vet == null)
            return NotFound();

        // The e-mail (login name) and password are not changed from this form.
        model.Email = vet.User.Email!;
        ModelState.Remove(nameof(model.Email));
        ModelState.Remove(nameof(model.Password));

        if (await db.Veterinarians.AnyAsync(v => v.LicenseNo == model.LicenseNo && v.Id != id))
            ModelState.AddModelError(nameof(model.LicenseNo), "Bu sicil numarası başka bir hekime ait.");

        if (!ModelState.IsValid)
        {
            model.Id = id;
            await LoadOptionsAsync(model);
            return View("Form", model);
        }

        CopyFormToVeterinarian(model, vet);
        vet.User.FullName = $"{vet.FirstName} {vet.LastName}";
        vet.User.PhoneNumber = vet.Phone;

        // Replace the specialty and service links with the ticked check-boxes.
        db.VeterinarianSpecialties.RemoveRange(db.VeterinarianSpecialties.Where(x => x.VeterinarianId == id));
        db.VeterinarianClinicServices.RemoveRange(db.VeterinarianClinicServices.Where(x => x.VeterinarianId == id));
        await db.SaveChangesAsync();
        await SaveSpecialtiesAndServicesAsync(id, model);

        TempData["Success"] = "Hekim bilgileri güncellendi.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var vet = await db.Veterinarians.FindAsync(id);
        if (vet == null)
            return NotFound();

        ViewData["BlockedReason"] = await HasHistoryAsync(id)
            ? "Bu hekime ait randevu, muayene veya aşı kayıtları var. Silmek yerine düzenleyip pasif yapabilirsiniz."
            : null;
        return View(vet);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var vet = await db.Veterinarians.Include(v => v.User).FirstOrDefaultAsync(v => v.Id == id);
        if (vet == null)
            return NotFound();

        if (await HasHistoryAsync(id))
        {
            TempData["Error"] = "Bu hekime ait kayıtlar olduğu için silinemez; pasif yapabilirsiniz.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // Weekly hours and time off are removed first (their foreign keys do not cascade);
        // specialty/service links are removed automatically. Then the login account is deleted.
        db.VeterinarianAvailabilities.RemoveRange(db.VeterinarianAvailabilities.Where(a => a.VeterinarianId == id));
        db.VeterinarianTimeOffs.RemoveRange(db.VeterinarianTimeOffs.Where(t => t.VeterinarianId == id));
        db.Veterinarians.Remove(vet);
        await db.SaveChangesAsync();
        await userManager.DeleteAsync(vet.User);

        TempData["Success"] = $"Vet. Hek. {vet.FirstName} {vet.LastName} silindi.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> HasHistoryAsync(int vetId) =>
        await db.Appointments.AnyAsync(a => a.VeterinarianId == vetId)
        || await db.ExaminationRecords.AnyAsync(e => e.VeterinarianId == vetId)
        || await db.Vaccinations.AnyAsync(v => v.VeterinarianId == vetId);

    private static void CopyFormToVeterinarian(VeterinarianFormViewModel model, Veterinarian vet)
    {
        vet.FirstName = model.FirstName.Trim();
        vet.LastName = model.LastName.Trim();
        vet.LicenseNo = model.LicenseNo.Trim();
        vet.Phone = model.Phone?.Trim();
        vet.IsActive = model.IsActive;
    }

    private async Task SaveSpecialtiesAndServicesAsync(int vetId, VeterinarianFormViewModel model)
    {
        // Only ids that really exist are saved (posted ids are not trusted blindly).
        var specialtyIds = await db.Specialties.Where(s => model.SelectedSpecialtyIds.Contains(s.Id)).Select(s => s.Id).ToListAsync();
        var serviceIds = await db.ClinicServices.Where(s => model.SelectedServiceIds.Contains(s.Id)).Select(s => s.Id).ToListAsync();

        foreach (var specialtyId in specialtyIds)
            db.VeterinarianSpecialties.Add(new VeterinarianSpecialty { VeterinarianId = vetId, SpecialtyId = specialtyId });
        foreach (var serviceId in serviceIds)
            db.VeterinarianClinicServices.Add(new VeterinarianClinicService { VeterinarianId = vetId, ServiceId = serviceId });

        await db.SaveChangesAsync();
    }

    private async Task LoadOptionsAsync(VeterinarianFormViewModel model)
    {
        model.SpecialtyOptions = await db.Specialties
            .Where(s => s.IsActive || model.SelectedSpecialtyIds.Contains(s.Id))
            .OrderBy(s => s.Name)
            .Select(s => new CheckboxOption(s.Id, s.Name))
            .ToListAsync();
        model.ServiceOptions = await db.ClinicServices
            .Where(s => s.IsActive || model.SelectedServiceIds.Contains(s.Id))
            .OrderBy(s => s.Name)
            .Select(s => new CheckboxOption(s.Id, s.Name))
            .ToListAsync();
    }

    private async Task LoadScheduleAsync(VeterinarianDetailsViewModel model)
    {
        model.Availabilities = await db.VeterinarianAvailabilities
            .Where(a => a.VeterinarianId == model.Id)
            .ToListAsync();
        model.Availabilities = model.Availabilities
            .OrderBy(a => a.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)a.DayOfWeek)
            .ThenBy(a => a.StartTime)
            .ToList();
        model.TimeOffs = await db.VeterinarianTimeOffs
            .Where(t => t.VeterinarianId == model.Id && t.EndDateTime >= DateTime.Now)
            .OrderBy(t => t.StartDateTime)
            .ToListAsync();
        model.UpcomingAppointments = await AppointmentQueries.ToRows(
                db.Appointments
                    .Where(a => a.VeterinarianId == model.Id && a.StartDateTime >= DateTime.Today
                                && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Approved))
                    .OrderBy(a => a.StartDateTime)
                    .Take(10))
            .ToListAsync();
    }
}
