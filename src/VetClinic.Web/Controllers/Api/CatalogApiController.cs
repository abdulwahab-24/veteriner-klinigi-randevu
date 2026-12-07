using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Infrastructure;
using VetClinic.Web.Models.Dtos;
using VetClinic.Web.Services;

namespace VetClinic.Web.Controllers.Api;

/// <summary>Services, veterinarians and free appointment slots. Readable by every signed-in user.</summary>
[Route("api")]
public class CatalogApiController(
    VetClinicDbContext db,
    CurrentUserService currentUserService,
    PetService petService,
    AppointmentService appointmentService) : ApiControllerBase(currentUserService)
{
    /// <summary>GET /api/services - active services with price and duration.</summary>
    [HttpGet("services")]
    public async Task<ActionResult<List<ServiceDto>>> GetServices() =>
        await db.ClinicServices
            .AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new ServiceDto(s.Id, s.Name, s.Description, s.Price, s.DurationMinutes))
            .ToListAsync();

    /// <summary>GET /api/veterinarians?specialty=Cerrahi&amp;serviceId=1 - active veterinarians, optionally filtered.</summary>
    [HttpGet("veterinarians")]
    public async Task<ActionResult<List<VeterinarianDto>>> GetVeterinarians(string? specialty, int? serviceId)
    {
        var query = db.Veterinarians.AsNoTracking().Where(v => v.IsActive);
        if (!string.IsNullOrWhiteSpace(specialty))
            query = query.Where(v => v.Specialties.Any(s => s.Specialty.Name.Contains(specialty)));
        if (serviceId != null)
            query = query.Where(v => v.Services.Any(s => s.ServiceId == serviceId && s.IsActive));

        return await ProjectVeterinarians(query.OrderBy(v => v.FirstName).ThenBy(v => v.LastName));
    }

    /// <summary>GET /api/veterinarians/5</summary>
    [HttpGet("veterinarians/{id:int}")]
    public async Task<ActionResult<VeterinarianDto>> GetVeterinarian(int id)
    {
        var vet = (await ProjectVeterinarians(db.Veterinarians.AsNoTracking().Where(v => v.Id == id && v.IsActive))).FirstOrDefault();
        return vet == null ? NotFoundProblem("Hekim bulunamadı.") : vet;
    }

    /// <summary>
    /// GET /api/availability?serviceId=1&amp;date=2026-12-21[&amp;petId=3] - veterinarians who offer the
    /// service and their free slots on that day. With petId, the pet's own appointments are excluded too.
    /// </summary>
    [HttpGet("availability")]
    public async Task<ActionResult<List<AvailableVeterinarianDto>>> GetAvailability(int serviceId, DateOnly date, int? petId)
    {
        if (!await db.ClinicServices.AnyAsync(s => s.Id == serviceId && s.IsActive))
            return BadRequestProblem("Geçerli bir serviceId gönderin.");

        var today = DateOnly.FromDateTime(DateTime.Today);
        if (date < today || date > today.AddDays(AppointmentService.MaxDaysAhead))
            return BadRequestProblem($"Tarih bugün ile {AppointmentService.MaxDaysAhead} gün sonrası arasında olmalıdır.");

        if (petId != null)
        {
            var user = await GetCurrentUserAsync();
            if (await petService.FindVisibleAsync(user, petId.Value) == null)
                return NotFoundProblem("Evcil hayvan bulunamadı.");
        }

        return await appointmentService.GetAvailableVeterinariansAsync(serviceId, date, petId);
    }

    private async Task<List<VeterinarianDto>> ProjectVeterinarians(IQueryable<Models.Entities.Veterinarian> query)
    {
        var rows = await query
            .Select(v => new
            {
                v.Id,
                Name = v.FirstName + " " + v.LastName,
                v.Phone,
                v.IsActive,
                Specialties = v.Specialties.Select(s => s.Specialty.Name).ToList(),
                Services = v.Services.Where(s => s.IsActive && s.Service.IsActive)
                    .Select(s => new ServiceDto(s.Service.Id, s.Service.Name, s.Service.Description, s.Service.Price, s.Service.DurationMinutes))
                    .ToList(),
                Hours = v.Availabilities.OrderBy(a => a.DayOfWeek).ThenBy(a => a.StartTime)
                    .Select(a => new { a.DayOfWeek, a.StartTime, a.EndTime }).ToList()
            })
            .ToListAsync();

        // Day names and "HH:mm" are formatted in memory (not translatable to SQL).
        return rows.Select(v => new VeterinarianDto(
                v.Id, v.Name, v.Phone, v.Specialties, v.Services,
                v.Hours.Select(h => new WorkingHourDto(Display.DayName(h.DayOfWeek), h.StartTime.ToString("HH:mm"), h.EndTime.ToString("HH:mm"))).ToList(),
                v.IsActive))
            .ToList();
    }
}
