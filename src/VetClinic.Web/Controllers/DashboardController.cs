using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetClinic.Web.Services;

namespace VetClinic.Web.Controllers;

/// <summary>Start page after login. Each role gets its own dashboard.</summary>
[Authorize]
public class DashboardController(CurrentUserService currentUserService, DashboardService dashboardService) : Controller
{
    public async Task<IActionResult> Index()
    {
        var currentUser = await currentUserService.GetAsync(User);

        if (currentUser.IsAdmin)
            return View("Admin", await dashboardService.GetAdminDashboardAsync());

        if (currentUser.IsVeterinarian)
            return View("Veterinarian", await dashboardService.GetVeterinarianDashboardAsync(currentUser.VeterinarianId!.Value));

        if (currentUser.IsMember)
            return View("Member", await dashboardService.GetMemberDashboardAsync(currentUser.OwnerId!.Value));

        // A signed-in account without a matching profile (e.g. a deactivated veterinarian).
        return View("NoProfile");
    }
}
