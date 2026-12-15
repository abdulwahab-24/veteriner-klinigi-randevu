using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;
using VetClinic.Web.Services;

namespace VetClinic.Web.Controllers;

/// <summary>
/// "Profilim": a member reads and changes his/her own owner profile (name, phone, address).
/// The profile always comes from the login, never from the address or the form, so one member
/// cannot open or change another member's data. Admin and veterinarians manage owners elsewhere.
/// </summary>
[Authorize(Roles = AppRoles.Member)]
public class ProfileController(VetClinicDbContext db, CurrentUserService currentUserService) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var owner = await FindOwnOwnerAsync();
        if (owner == null)
            return RedirectToAction("Index", "Dashboard"); // no linked profile: the dashboard explains it

        return View(new ProfileViewModel
        {
            FirstName = owner.FirstName,
            LastName = owner.LastName,
            Phone = owner.Phone,
            Address = owner.Address,
            Email = owner.User!.Email ?? string.Empty
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(ProfileViewModel model)
    {
        var owner = await FindOwnOwnerAsync();
        if (owner == null)
            return RedirectToAction("Index", "Dashboard");

        model.Email = owner.User!.Email ?? string.Empty;
        if (!ModelState.IsValid)
            return View(model);

        owner.FirstName = model.FirstName.Trim();
        owner.LastName = model.LastName.Trim();
        owner.Phone = model.Phone.Trim();
        owner.Address = string.IsNullOrWhiteSpace(model.Address) ? null : model.Address.Trim();

        // The account keeps the same name and phone as the profile (both are set together at registration).
        owner.User.FullName = $"{owner.FirstName} {owner.LastName}";
        owner.User.PhoneNumber = owner.Phone;

        await db.SaveChangesAsync();

        TempData["Success"] = "Profil bilgileriniz güncellendi.";
        return RedirectToAction(nameof(Index), new { id = (string?)null }); // drop any id typed into the address
    }

    /// <summary>The owner profile linked to the signed-in member, with the account; null if there is none.</summary>
    private async Task<Owner?> FindOwnOwnerAsync()
    {
        var user = await currentUserService.GetAsync(User);
        if (user.OwnerId == null)
            return null;
        return await db.Owners.Include(o => o.User).FirstOrDefaultAsync(o => o.Id == user.OwnerId && o.UserId == user.UserId);
    }
}
