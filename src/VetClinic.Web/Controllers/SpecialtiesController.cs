using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;

namespace VetClinic.Web.Controllers;

/// <summary>Veterinarian specialties (small animals, surgery, dermatology, ...). Admin only.</summary>
[Authorize(Roles = AppRoles.Admin)]
public class SpecialtiesController(VetClinicDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        var specialties = await db.Specialties
            .OrderBy(s => s.Name)
            .Select(s => new SpecialtyListItemViewModel
            {
                Id = s.Id,
                Name = s.Name,
                IsActive = s.IsActive,
                VeterinarianCount = s.Veterinarians.Count
            })
            .ToListAsync();

        return View(specialties);
    }

    [HttpGet]
    public IActionResult Create() => View("Form", new SpecialtyFormViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(SpecialtyFormViewModel model)
    {
        if (await db.Specialties.AnyAsync(s => s.Name == model.Name))
            ModelState.AddModelError(nameof(model.Name), "Bu isimde bir uzmanlık alanı zaten var.");

        if (!ModelState.IsValid)
            return View("Form", model);

        db.Specialties.Add(new Specialty { Name = model.Name.Trim(), IsActive = model.IsActive });
        await db.SaveChangesAsync();

        TempData["Success"] = $"'{model.Name}' uzmanlık alanı eklendi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var specialty = await db.Specialties.FindAsync(id);
        if (specialty == null)
            return NotFound();

        return View("Form", new SpecialtyFormViewModel { Id = specialty.Id, Name = specialty.Name, IsActive = specialty.IsActive });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, SpecialtyFormViewModel model)
    {
        var specialty = await db.Specialties.FindAsync(id);
        if (specialty == null)
            return NotFound();

        if (await db.Specialties.AnyAsync(s => s.Name == model.Name && s.Id != id))
            ModelState.AddModelError(nameof(model.Name), "Bu isimde bir uzmanlık alanı zaten var.");

        if (!ModelState.IsValid)
        {
            model.Id = id;
            return View("Form", model);
        }

        specialty.Name = model.Name.Trim();
        specialty.IsActive = model.IsActive;
        await db.SaveChangesAsync();

        TempData["Success"] = $"'{specialty.Name}' güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var specialty = await db.Specialties.FindAsync(id);
        if (specialty == null)
            return NotFound();

        ViewData["VeterinarianCount"] = await db.VeterinarianSpecialties.CountAsync(x => x.SpecialtyId == id);
        return View(specialty);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var specialty = await db.Specialties.FindAsync(id);
        if (specialty == null)
            return NotFound();

        // Removing a specialty also removes it from the veterinarians that had it (cascade on the link table).
        db.Specialties.Remove(specialty);
        await db.SaveChangesAsync();

        TempData["Success"] = $"'{specialty.Name}' silindi.";
        return RedirectToAction(nameof(Index));
    }
}
