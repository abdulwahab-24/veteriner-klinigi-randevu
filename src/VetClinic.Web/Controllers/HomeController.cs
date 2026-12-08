using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models;
using VetClinic.Web.Models.ViewModels;

namespace VetClinic.Web.Controllers;

public class HomeController(VetClinicDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        // Signed-in users go straight to their own dashboard.
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Dashboard");

        var model = new HomeViewModel
        {
            Services = await db.ClinicServices
                .Where(s => s.IsActive)
                .OrderBy(s => s.Name)
                .Select(s => new HomeServiceViewModel
                {
                    Name = s.Name,
                    Description = s.Description,
                    DurationMinutes = s.DurationMinutes,
                    Price = s.Price
                })
                .ToListAsync(),
            Veterinarians = await db.Veterinarians
                .Where(v => v.IsActive)
                .OrderBy(v => v.FirstName)
                .Select(v => new HomeVeterinarianViewModel
                {
                    FullName = v.FirstName + " " + v.LastName,
                    Specialties = v.Specialties.Select(s => s.Specialty.Name).ToList()
                })
                .ToListAsync(),
            WorkingHours = await db.ClinicWorkingHours.OrderBy(h => h.DayOfWeek).ToListAsync()
        };

        return View(model);
    }

    public IActionResult Privacy() => View();

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
