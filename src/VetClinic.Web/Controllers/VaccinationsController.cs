using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;
using VetClinic.Web.Services;

namespace VetClinic.Web.Controllers;

/// <summary>
/// Vaccination records. Admin and veterinarians record vaccines; members can only read the records
/// of their own pets. Every pet id is checked through PetService.VisiblePets.
/// </summary>
[Authorize]
public class VaccinationsController(
    VetClinicDbContext db,
    CurrentUserService currentUserService,
    PetService petService) : Controller
{
    public async Task<IActionResult> Index(string? search, bool upcoming = false)
    {
        var user = await currentUserService.GetAsync(User);
        var visiblePetIds = petService.VisiblePets(user).Select(p => p.Id);
        var query = db.Vaccinations.Where(v => visiblePetIds.Contains(v.PetId));

        if (!string.IsNullOrWhiteSpace(search))
        {
            search = search.Trim();
            query = query.Where(v => v.Pet.Name.Contains(search) || v.VaccineName.Contains(search)
                                     || (v.Pet.Owner.FirstName + " " + v.Pet.Owner.LastName).Contains(search));
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        if (upcoming)
            query = query.Where(v => v.NextDueDate != null && v.NextDueDate >= today);

        ViewData["Search"] = search;
        ViewData["Upcoming"] = upcoming;
        ViewData["CanCreate"] = user.IsAdmin || user.IsVeterinarian;
        ViewData["CurrentVeterinarianId"] = user.VeterinarianId;
        ViewData["IsAdmin"] = user.IsAdmin;
        ViewData["ShowOwner"] = !user.IsMember;
        ViewData["Title"] = user.IsMember ? "Aşı Takvimi" : "Aşı Kayıtları";

        var items = await (upcoming ? query.OrderBy(v => v.NextDueDate) : query.OrderByDescending(v => v.AdministeredDate))
            .Select(v => new VaccinationListItemViewModel
            {
                Id = v.Id,
                PetId = v.PetId,
                PetName = v.Pet.Name,
                OwnerName = v.Pet.Owner.FirstName + " " + v.Pet.Owner.LastName,
                VaccineName = v.VaccineName,
                AdministeredDate = v.AdministeredDate,
                NextDueDate = v.NextDueDate,
                VeterinarianId = v.VeterinarianId,
                VeterinarianName = v.Veterinarian.FirstName + " " + v.Veterinarian.LastName
            })
            .ToListAsync();

        return View(items);
    }

    [HttpGet]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Veterinarian)]
    public async Task<IActionResult> Create(int? petId)
    {
        var user = await currentUserService.GetAsync(User);
        await LoadListsAsync(user);
        return View("Form", new VaccinationFormViewModel { PetId = petId, VeterinarianId = user.VeterinarianId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Veterinarian)]
    public async Task<IActionResult> Create(VaccinationFormViewModel model)
    {
        var user = await currentUserService.GetAsync(User);
        var veterinarianId = user.IsAdmin ? model.VeterinarianId : user.VeterinarianId;
        await ValidateAsync(user, model, veterinarianId);

        if (!ModelState.IsValid)
        {
            await LoadListsAsync(user);
            return View("Form", model);
        }

        var vaccination = new Vaccination { CreatedAt = DateTime.Now };
        CopyFormToVaccination(model, vaccination, veterinarianId!.Value);
        db.Vaccinations.Add(vaccination);
        await db.SaveChangesAsync();

        TempData["Success"] = $"{model.VaccineName} aşısı kaydedildi.";
        return RedirectToAction("Details", "Pets", new { id = vaccination.PetId });
    }

    [HttpGet]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Veterinarian)]
    public async Task<IActionResult> Edit(int id)
    {
        var user = await currentUserService.GetAsync(User);
        var vaccination = await FindEditableAsync(user, id);
        if (vaccination == null)
            return NotFound();

        await LoadListsAsync(user);
        return View("Form", new VaccinationFormViewModel
        {
            Id = vaccination.Id,
            PetId = vaccination.PetId,
            VeterinarianId = vaccination.VeterinarianId,
            VaccineName = vaccination.VaccineName,
            AdministeredDate = vaccination.AdministeredDate,
            NextDueDate = vaccination.NextDueDate,
            BatchNumber = vaccination.BatchNumber,
            Notes = vaccination.Notes
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Veterinarian)]
    public async Task<IActionResult> Edit(int id, VaccinationFormViewModel model)
    {
        var user = await currentUserService.GetAsync(User);
        var vaccination = await FindEditableAsync(user, id);
        if (vaccination == null)
            return NotFound();

        var veterinarianId = user.IsAdmin ? model.VeterinarianId : vaccination.VeterinarianId;
        await ValidateAsync(user, model, veterinarianId);

        if (!ModelState.IsValid)
        {
            model.Id = id;
            await LoadListsAsync(user);
            return View("Form", model);
        }

        CopyFormToVaccination(model, vaccination, veterinarianId!.Value);
        await db.SaveChangesAsync();

        TempData["Success"] = "Aşı kaydı güncellendi.";
        return RedirectToAction("Details", "Pets", new { id = vaccination.PetId });
    }

    [HttpGet]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Veterinarian)]
    public async Task<IActionResult> Delete(int id)
    {
        var user = await currentUserService.GetAsync(User);
        var vaccination = await FindEditableAsync(user, id);
        if (vaccination == null)
            return NotFound();

        return View(vaccination);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Veterinarian)]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var user = await currentUserService.GetAsync(User);
        var vaccination = await FindEditableAsync(user, id);
        if (vaccination == null)
            return NotFound();

        db.Vaccinations.Remove(vaccination);
        await db.SaveChangesAsync();

        TempData["Success"] = "Aşı kaydı silindi.";
        return RedirectToAction("Details", "Pets", new { id = vaccination.PetId });
    }

    /// <summary>Admin may change any record; a veterinarian only the records he/she entered.</summary>
    private async Task<Vaccination?> FindEditableAsync(CurrentUser user, int id)
    {
        var vaccination = await db.Vaccinations.Include(v => v.Pet).FirstOrDefaultAsync(v => v.Id == id);
        if (vaccination == null)
            return null;
        if (user.IsAdmin || (user.IsVeterinarian && vaccination.VeterinarianId == user.VeterinarianId))
            return vaccination;
        return null;
    }

    private async Task ValidateAsync(CurrentUser user, VaccinationFormViewModel model, int? veterinarianId)
    {
        // The pet must be one the user is allowed to see (prevents changing the id in the form).
        var pet = model.PetId == null ? null : await petService.FindVisibleAsync(user, model.PetId.Value);
        if (model.PetId != null && pet == null)
            ModelState.AddModelError(nameof(model.PetId), "Seçilen evcil hayvan bulunamadı.");

        if (pet?.BirthDate != null && model.AdministeredDate.HasValue
            && DateOnly.FromDateTime(model.AdministeredDate.Value) < pet.BirthDate)
            ModelState.AddModelError(nameof(model.AdministeredDate), "Uygulama tarihi hayvanın doğum tarihinden önce olamaz.");

        if (veterinarianId == null || !await db.Veterinarians.AnyAsync(v => v.Id == veterinarianId))
            ModelState.AddModelError(nameof(model.VeterinarianId), "Uygulayan hekimi seçiniz.");
    }

    private static void CopyFormToVaccination(VaccinationFormViewModel model, Vaccination vaccination, int veterinarianId)
    {
        vaccination.PetId = model.PetId!.Value;
        vaccination.VeterinarianId = veterinarianId;
        vaccination.VaccineName = model.VaccineName.Trim();
        vaccination.AdministeredDate = model.AdministeredDate!.Value.Date;
        vaccination.NextDueDate = model.NextDueDate;
        vaccination.BatchNumber = model.BatchNumber?.Trim();
        vaccination.Notes = model.Notes?.Trim();
    }

    private async Task LoadListsAsync(CurrentUser user)
    {
        var pets = await petService.VisiblePets(user)
            .Where(p => p.IsActive)
            .OrderBy(p => p.Name)
            .Select(p => new { p.Id, Name = p.Name + " (" + p.Owner.FirstName + " " + p.Owner.LastName + ")" })
            .ToListAsync();
        ViewData["Pets"] = new SelectList(pets, "Id", "Name");

        ViewData["IsAdmin"] = user.IsAdmin;
        if (user.IsAdmin)
        {
            var vets = await db.Veterinarians
                .Where(v => v.IsActive)
                .OrderBy(v => v.FirstName)
                .Select(v => new { v.Id, Name = v.FirstName + " " + v.LastName })
                .ToListAsync();
            ViewData["Veterinarians"] = new SelectList(vets, "Id", "Name");
        }
    }
}
