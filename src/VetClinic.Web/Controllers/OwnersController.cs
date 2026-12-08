using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;
using VetClinic.Web.Services;

namespace VetClinic.Web.Controllers;

/// <summary>
/// Pet owners. Only the Admin manages owners; members see their own data through
/// the Pets and Appointments pages, which are filtered to their own records.
/// </summary>
[Authorize(Roles = AppRoles.Admin)]
public class OwnersController(VetClinicDbContext db) : Controller
{
    public async Task<IActionResult> Index(string? search)
    {
        var query = db.Owners.AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            search = search.Trim();
            query = query.Where(o => (o.FirstName + " " + o.LastName).Contains(search)
                                     || o.Phone.Contains(search)
                                     || (o.Email != null && o.Email.Contains(search)));
        }

        ViewData["Search"] = search;
        var owners = await query
            .OrderBy(o => o.FirstName).ThenBy(o => o.LastName)
            .Select(o => new OwnerListItemViewModel
            {
                Id = o.Id,
                FullName = o.FirstName + " " + o.LastName,
                Phone = o.Phone,
                Email = o.Email,
                PetCount = o.Pets.Count,
                HasAccount = o.UserId != null,
                IsActive = o.IsActive
            })
            .ToListAsync();

        return View(owners);
    }

    public async Task<IActionResult> Details(int id)
    {
        var owner = await db.Owners
            .Where(o => o.Id == id)
            .Select(o => new OwnerDetailsViewModel
            {
                Id = o.Id,
                FullName = o.FirstName + " " + o.LastName,
                Phone = o.Phone,
                Email = o.Email,
                Address = o.Address,
                IsActive = o.IsActive,
                HasAccount = o.UserId != null,
                CreatedAt = o.CreatedAt
            })
            .FirstOrDefaultAsync();

        if (owner == null)
            return NotFound();

        owner.Pets = await PetQueries.ToListItems(db.Pets.Where(p => p.OwnerId == id).OrderBy(p => p.Name)).ToListAsync();
        owner.RecentAppointments = await AppointmentQueries.ToRows(
                db.Appointments.Where(a => a.Pet.OwnerId == id).OrderByDescending(a => a.StartDateTime).Take(10))
            .ToListAsync();

        return View(owner);
    }

    [HttpGet]
    public IActionResult Create() => View("Form", new OwnerFormViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(OwnerFormViewModel model)
    {
        if (!ModelState.IsValid)
            return View("Form", model);

        var owner = new Owner
        {
            FirstName = model.FirstName.Trim(),
            LastName = model.LastName.Trim(),
            Phone = model.Phone.Trim(),
            Email = model.Email?.Trim(),
            Address = model.Address?.Trim(),
            IsActive = model.IsActive,
            CreatedAt = DateTime.Now
        };
        db.Owners.Add(owner);
        await db.SaveChangesAsync();

        TempData["Success"] = $"{owner.FirstName} {owner.LastName} kaydedildi.";
        return RedirectToAction(nameof(Details), new { id = owner.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var owner = await db.Owners.FindAsync(id);
        if (owner == null)
            return NotFound();

        return View("Form", new OwnerFormViewModel
        {
            Id = owner.Id,
            FirstName = owner.FirstName,
            LastName = owner.LastName,
            Phone = owner.Phone,
            Email = owner.Email,
            Address = owner.Address,
            IsActive = owner.IsActive
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, OwnerFormViewModel model)
    {
        var owner = await db.Owners.FindAsync(id);
        if (owner == null)
            return NotFound();

        if (!ModelState.IsValid)
        {
            model.Id = id;
            return View("Form", model);
        }

        owner.FirstName = model.FirstName.Trim();
        owner.LastName = model.LastName.Trim();
        owner.Phone = model.Phone.Trim();
        owner.Email = model.Email?.Trim();
        owner.Address = model.Address?.Trim();
        owner.IsActive = model.IsActive;
        await db.SaveChangesAsync();

        TempData["Success"] = "Hayvan sahibi bilgileri güncellendi.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var owner = await db.Owners.FindAsync(id);
        if (owner == null)
            return NotFound();

        ViewData["BlockedReason"] = await GetDeleteBlockReasonAsync(owner);
        return View(owner);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var owner = await db.Owners.FindAsync(id);
        if (owner == null)
            return NotFound();

        var reason = await GetDeleteBlockReasonAsync(owner);
        if (reason != null)
        {
            TempData["Error"] = reason;
            return RedirectToAction(nameof(Details), new { id });
        }

        db.Owners.Remove(owner);
        await db.SaveChangesAsync();

        TempData["Success"] = $"{owner.FirstName} {owner.LastName} silindi.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Owners with pets or with a member account cannot be deleted (they can be made passive).</summary>
    private async Task<string?> GetDeleteBlockReasonAsync(Owner owner)
    {
        if (await db.Pets.AnyAsync(p => p.OwnerId == owner.Id))
            return "Bu kişiye kayıtlı evcil hayvanlar var. Önce hayvan kayıtlarını kaldırın veya kişiyi pasif yapın.";

        if (owner.UserId != null)
            return "Bu kişinin bir üyelik hesabı var. Kaydı silmek yerine pasif yapabilirsiniz.";

        return null;
    }
}
