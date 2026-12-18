using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Infrastructure;
using VetClinic.Web.Models.Dtos;

namespace VetClinic.Web.Services;

/// <summary>
/// Vaccination history and upcoming doses of a pet. Shared by the pet details page,
/// the REST API and the MCP "asi_takvimi" tool. Access is always checked through PetService.
/// </summary>
public class VaccinationService(VetClinicDbContext db, PetService petService)
{
    /// <summary>Returns the schedule, or null if the pet does not exist or the user may not see it.</summary>
    public async Task<VaccinationScheduleDto?> GetScheduleAsync(CurrentUser user, int petId)
    {
        var pet = await petService.VisiblePets(user)
            .AsNoTracking()
            .Where(p => p.Id == petId)
            .Select(p => new { p.Id, p.Name, p.Species, OwnerName = p.Owner.FirstName + " " + p.Owner.LastName })
            .FirstOrDefaultAsync();

        if (pet == null)
            return null;

        var history = await db.Vaccinations.AsNoTracking()
            .Where(v => v.PetId == petId)
            .OrderByDescending(v => v.AdministeredDate)
            .Select(v => new VaccinationDto
            {
                Id = v.Id,
                VaccineName = v.VaccineName,
                AdministeredDate = v.AdministeredDate,
                NextDueDate = v.NextDueDate,
                VeterinarianName = v.Veterinarian.FirstName + " " + v.Veterinarian.LastName,
                BatchNumber = v.BatchNumber,
                Notes = v.Notes
            })
            .ToListAsync();

        var today = DateOnly.FromDateTime(DateTime.Today);

        // For each vaccine only the most recent record decides when the next dose is due.
        var latestPerVaccine = history
            .GroupBy(v => v.VaccineName.Trim().ToLower())
            .Select(g => g.First()) // history is already newest first
            .Where(v => v.NextDueDate.HasValue)
            .ToList();

        return new VaccinationScheduleDto
        {
            PetId = pet.Id,
            PetName = pet.Name,
            Species = Display.SpeciesName(pet.Species),
            OwnerName = pet.OwnerName,
            History = history,
            Upcoming = latestPerVaccine
                .Where(v => v.NextDueDate >= today)
                .OrderBy(v => v.NextDueDate)
                .Select(v => ToDose(v, today))
                .ToList(),
            Overdue = latestPerVaccine
                .Where(v => v.NextDueDate < today)
                .OrderBy(v => v.NextDueDate)
                .Select(v => ToDose(v, today))
                .ToList()
        };
    }

    /// <summary>
    /// Finds the user's visible pets by name (case-insensitive) and returns their schedules.
    /// Used by the MCP tool, where the user types a pet's name instead of an id.
    /// </summary>
    public async Task<List<VaccinationScheduleDto>> GetSchedulesByPetNameAsync(CurrentUser user, string petName)
    {
        var name = petName.Trim();
        var petIds = await petService.VisiblePets(user)
            .Where(p => p.Name == name)
            .Select(p => p.Id)
            .ToListAsync();

        var schedules = new List<VaccinationScheduleDto>();
        foreach (var id in petIds)
        {
            var schedule = await GetScheduleAsync(user, id);
            if (schedule != null)
                schedules.Add(schedule);
        }
        return schedules;
    }

    private static UpcomingDoseDto ToDose(VaccinationDto v, DateOnly today) => new()
    {
        VaccineName = v.VaccineName,
        DueDate = v.NextDueDate!.Value,
        DaysLeft = v.NextDueDate!.Value.DayNumber - today.DayNumber
    };
}
