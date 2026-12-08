using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;

namespace VetClinic.Web.Controllers;

/// <summary>Clinic services (examination, vaccination, ...) with duration and price. Admin only.</summary>
[Authorize(Roles = AppRoles.Admin)]
public class ServicesController(VetClinicDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        var services = await db.ClinicServices
            .OrderBy(s => s.Name)
            .Select(s => new ServiceListItemViewModel
            {
                Id = s.Id,
                Name = s.Name,
                Description = s.Description,
                DurationMinutes = s.DurationMinutes,
                Price = s.Price,
                IsActive = s.IsActive,
                VeterinarianCount = s.Veterinarians.Count(v => v.Veterinarian.IsActive),
                AppointmentCount = db.Appointments.Count(a => a.ServiceId == s.Id)
            })
            .ToListAsync();

        return View(services);
    }

    [HttpGet]
    public IActionResult Create() => View("Form", new ServiceFormViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ServiceFormViewModel model)
    {
        if (await db.ClinicServices.AnyAsync(s => s.Name == model.Name))
            ModelState.AddModelError(nameof(model.Name), "Bu isimde bir hizmet zaten var.");

        if (!ModelState.IsValid)
            return View("Form", model);

        db.ClinicServices.Add(new ClinicService
        {
            Name = model.Name.Trim(),
            Description = model.Description?.Trim(),
            DurationMinutes = model.DurationMinutes,
            Price = model.Price,
            IsActive = model.IsActive
        });
        await db.SaveChangesAsync();

        TempData["Success"] = $"'{model.Name}' hizmeti eklendi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var service = await db.ClinicServices.FindAsync(id);
        if (service == null)
            return NotFound();

        return View("Form", new ServiceFormViewModel
        {
            Id = service.Id,
            Name = service.Name,
            Description = service.Description,
            DurationMinutes = service.DurationMinutes,
            Price = service.Price,
            IsActive = service.IsActive
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, ServiceFormViewModel model)
    {
        var service = await db.ClinicServices.FindAsync(id);
        if (service == null)
            return NotFound();

        if (await db.ClinicServices.AnyAsync(s => s.Name == model.Name && s.Id != id))
            ModelState.AddModelError(nameof(model.Name), "Bu isimde bir hizmet zaten var.");

        if (!ModelState.IsValid)
        {
            model.Id = id;
            return View("Form", model);
        }

        // Existing appointments keep their own copy of name, duration and price,
        // so changing a service here does not change past bookings.
        service.Name = model.Name.Trim();
        service.Description = model.Description?.Trim();
        service.DurationMinutes = model.DurationMinutes;
        service.Price = model.Price;
        service.IsActive = model.IsActive;
        await db.SaveChangesAsync();

        TempData["Success"] = $"'{service.Name}' hizmeti güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var service = await db.ClinicServices.FindAsync(id);
        if (service == null)
            return NotFound();

        ViewData["AppointmentCount"] = await db.Appointments.CountAsync(a => a.ServiceId == id);
        return View(service);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var service = await db.ClinicServices.FindAsync(id);
        if (service == null)
            return NotFound();

        if (await db.Appointments.AnyAsync(a => a.ServiceId == id))
        {
            TempData["Error"] = "Bu hizmete ait randevular olduğu için silinemez. Bunun yerine pasif yapabilirsiniz.";
            return RedirectToAction(nameof(Index));
        }

        db.ClinicServices.Remove(service); // links to veterinarians are removed automatically (cascade)
        await db.SaveChangesAsync();

        TempData["Success"] = $"'{service.Name}' hizmeti silindi.";
        return RedirectToAction(nameof(Index));
    }
}
