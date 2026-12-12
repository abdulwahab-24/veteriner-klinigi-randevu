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
/// Pets. Admin: all pets. Member: only his/her own pets. Veterinarian: read-only access to
/// pets that have an appointment with him/her. A pet the user may not see returns 404,
/// even if the id is typed into the address bar.
/// </summary>
[Authorize]
public class PetsController(
    VetClinicDbContext db,
    CurrentUserService currentUserService,
    PetService petService,
    VaccinationService vaccinationService,
    PetPhotoStore photoStore) : Controller
{
    public async Task<IActionResult> Index(string? search, Species? species)
    {
        var user = await currentUserService.GetAsync(User);
        var query = petService.VisiblePets(user);

        if (!string.IsNullOrWhiteSpace(search))
        {
            search = search.Trim();
            query = query.Where(p => p.Name.Contains(search)
                                     || (p.Breed != null && p.Breed.Contains(search))
                                     || (p.Owner.FirstName + " " + p.Owner.LastName).Contains(search));
        }

        if (species.HasValue)
            query = query.Where(p => p.Species == species.Value);

        ViewData["Search"] = search;
        ViewData["Species"] = species;
        ViewData["ShowOwner"] = !user.IsMember;
        ViewData["CanCreate"] = user.IsAdmin || user.IsMember;
        ViewData["Title"] = user.IsMember ? "Evcil Hayvanlarım" : user.IsVeterinarian ? "Hastalarım" : "Evcil Hayvanlar";

        var pets = await PetQueries.ToListItems(query.OrderBy(p => p.Name)).ToListAsync();
        return View(pets);
    }

    public async Task<IActionResult> Details(int id)
    {
        var user = await currentUserService.GetAsync(User);
        var pet = await petService.FindVisibleAsync(user, id);
        if (pet == null)
            return NotFound();

        var model = new PetDetailsViewModel
        {
            Pet = pet,
            CanEdit = PetService.CanEdit(user, pet),
            CanAddMedicalRecords = user.IsAdmin || user.IsVeterinarian,
            HasPhoto = photoStore.Exists(id),
            Vaccinations = (await vaccinationService.GetScheduleAsync(user, id))!,
            Examinations = await db.ExaminationRecords
                .Where(e => e.PetId == id)
                .OrderByDescending(e => e.ExaminationDate)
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
                .ToListAsync(),
            Appointments = await AppointmentQueries.ToRows(
                    db.Appointments.Where(a => a.PetId == id).OrderByDescending(a => a.StartDateTime))
                .ToListAsync()
        };

        return View(model);
    }

    [HttpGet]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Member)]
    public async Task<IActionResult> Create(int? ownerId)
    {
        var user = await currentUserService.GetAsync(User);
        await LoadOwnerListAsync(user);
        return View("Form", new PetFormViewModel { OwnerId = user.IsAdmin ? ownerId : null });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Member)]
    public async Task<IActionResult> Create(PetFormViewModel model)
    {
        var user = await currentUserService.GetAsync(User);

        // Members always add pets to their own profile; a posted OwnerId is ignored.
        var ownerId = user.IsAdmin ? model.OwnerId : user.OwnerId;
        await ValidateOwnerAndMicrochipAsync(model, ownerId, petId: 0);
        var photo = await ReadPhotoAsync(model);

        if (!ModelState.IsValid)
        {
            await LoadOwnerListAsync(user);
            return View("Form", model);
        }

        var pet = new Pet { OwnerId = ownerId!.Value, CreatedAt = DateTime.Now };
        CopyFormToPet(model, pet);
        db.Pets.Add(pet);
        await db.SaveChangesAsync();
        if (photo != null)
            await photoStore.SaveAsync(pet.Id, photo);

        TempData["Success"] = $"{pet.Name} kaydedildi.";
        return RedirectToAction(nameof(Details), new { id = pet.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var user = await currentUserService.GetAsync(User);
        var pet = await petService.FindVisibleAsync(user, id);
        if (pet == null)
            return NotFound();
        if (!PetService.CanEdit(user, pet))
            return Forbid();

        await LoadOwnerListAsync(user);
        return View("Form", new PetFormViewModel
        {
            Id = pet.Id,
            OwnerId = pet.OwnerId,
            Name = pet.Name,
            Species = pet.Species,
            Breed = pet.Breed,
            Sex = pet.Sex,
            BirthDate = pet.BirthDate,
            WeightKg = pet.WeightKg,
            MicrochipNo = pet.MicrochipNo,
            Notes = pet.Notes,
            IsActive = pet.IsActive,
            HasPhoto = photoStore.Exists(pet.Id)
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, PetFormViewModel model)
    {
        var user = await currentUserService.GetAsync(User);
        var pet = await petService.FindVisibleAsync(user, id);
        if (pet == null)
            return NotFound();
        if (!PetService.CanEdit(user, pet))
            return Forbid();

        // Only the Admin may move a pet to another owner.
        var ownerId = user.IsAdmin ? model.OwnerId : pet.OwnerId;
        await ValidateOwnerAndMicrochipAsync(model, ownerId, petId: id);
        var photo = await ReadPhotoAsync(model);

        if (!ModelState.IsValid)
        {
            model.Id = id;
            model.HasPhoto = photoStore.Exists(id);
            await LoadOwnerListAsync(user);
            return View("Form", model);
        }

        pet.OwnerId = ownerId!.Value;
        CopyFormToPet(model, pet);
        await db.SaveChangesAsync();
        if (photo != null)
            await photoStore.SaveAsync(id, photo);
        else if (model.RemovePhoto)
            photoStore.Delete(id);

        TempData["Success"] = $"{pet.Name} güncellendi.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var user = await currentUserService.GetAsync(User);
        var pet = await petService.FindVisibleAsync(user, id);
        if (pet == null)
            return NotFound();
        if (!PetService.CanEdit(user, pet))
            return Forbid();

        ViewData["BlockedReason"] = await petService.HasHistoryAsync(id)
            ? "Bu hayvana ait randevu, muayene veya aşı kayıtları var. Kaydı silmek yerine düzenleyip pasif yapabilirsiniz."
            : null;
        return View(pet);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var user = await currentUserService.GetAsync(User);
        var pet = await petService.FindVisibleAsync(user, id);
        if (pet == null)
            return NotFound();
        if (!PetService.CanEdit(user, pet))
            return Forbid();

        if (await petService.HasHistoryAsync(id))
        {
            TempData["Error"] = "Bu hayvana ait kayıtlar olduğu için silinemez; pasif yapabilirsiniz.";
            return RedirectToAction(nameof(Details), new { id });
        }

        db.Pets.Remove(pet);
        await db.SaveChangesAsync();
        photoStore.Delete(id);

        TempData["Success"] = $"{pet.Name} silindi.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// The pet's photo, only for users who may see the pet (otherwise 404, like the details page).
    /// The browser may keep it but must check again with the server before using it.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Photo(int id)
    {
        var user = await currentUserService.GetAsync(User);
        if (await petService.FindVisibleAsync(user, id) == null)
            return NotFound();

        var photo = photoStore.Find(id);
        if (photo == null)
            return NotFound();

        Response.Headers.CacheControl = "private, no-cache";
        return PhysicalFile(photo.Path, photo.ContentType, enableRangeProcessing: false);
    }

    /// <summary>Checks an uploaded photo; an error is added to the form. Null when there is no valid upload.</summary>
    private async Task<PhotoUpload?> ReadPhotoAsync(PetFormViewModel model)
    {
        if (model.Photo == null)
            return null;
        var upload = await PetPhotoStore.ReadAsync(model.Photo);
        if (upload.Error == null)
            return upload;
        ModelState.AddModelError(nameof(model.Photo), upload.Error);
        return null;
    }

    private async Task ValidateOwnerAndMicrochipAsync(PetFormViewModel model, int? ownerId, int petId)
    {
        if (ownerId == null)
            ModelState.AddModelError(nameof(model.OwnerId), "Hayvan sahibi seçiniz.");
        else if (!await db.Owners.AnyAsync(o => o.Id == ownerId && o.IsActive))
            ModelState.AddModelError(nameof(model.OwnerId), "Seçilen hayvan sahibi bulunamadı veya pasif.");

        if (!string.IsNullOrWhiteSpace(model.MicrochipNo)
            && await db.Pets.AnyAsync(p => p.MicrochipNo == model.MicrochipNo.Trim() && p.Id != petId))
            ModelState.AddModelError(nameof(model.MicrochipNo), "Bu mikroçip numarası başka bir hayvana kayıtlı.");
    }

    private static void CopyFormToPet(PetFormViewModel model, Pet pet)
    {
        pet.Name = model.Name.Trim();
        pet.Species = model.Species!.Value;
        pet.Breed = model.Breed?.Trim();
        pet.Sex = model.Sex;
        pet.BirthDate = model.BirthDate;
        pet.WeightKg = model.WeightKg;
        pet.MicrochipNo = string.IsNullOrWhiteSpace(model.MicrochipNo) ? null : model.MicrochipNo.Trim();
        pet.Notes = model.Notes?.Trim();
        pet.IsActive = model.IsActive;
    }

    /// <summary>The owner drop-down is only needed (and only filled) for the Admin.</summary>
    private async Task LoadOwnerListAsync(CurrentUser user)
    {
        ViewData["IsAdmin"] = user.IsAdmin;
        if (!user.IsAdmin)
            return;

        var owners = await db.Owners
            .Where(o => o.IsActive)
            .OrderBy(o => o.FirstName).ThenBy(o => o.LastName)
            .Select(o => new { o.Id, Name = o.FirstName + " " + o.LastName + " (" + o.Phone + ")" })
            .ToListAsync();
        ViewData["Owners"] = new SelectList(owners, "Id", "Name");
    }
}
