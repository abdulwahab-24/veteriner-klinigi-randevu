using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Models.Dtos;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Services;

namespace VetClinic.Web.Controllers.Api;

/// <summary>
/// Pets and their vaccination schedules. Every query goes through PetService.VisiblePets, so a member
/// can only ever read his/her own pets (another id simply returns 404 - IDOR protection).
/// </summary>
[Route("api/pets")]
public class PetsApiController(
    CurrentUserService currentUserService,
    PetService petService,
    VaccinationService vaccinationService) : ApiControllerBase(currentUserService)
{
    /// <summary>GET /api/pets?species=Cat - pets visible to the caller.</summary>
    [HttpGet]
    public async Task<ActionResult<List<PetDto>>> GetPets(Species? species)
    {
        var user = await GetCurrentUserAsync();
        var query = petService.VisiblePets(user).AsNoTracking();
        if (species != null)
            query = query.Where(p => p.Species == species);

        return await Project(query.OrderBy(p => p.Name)).ToListAsync();
    }

    /// <summary>GET /api/pets/3</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<PetDto>> GetPet(int id)
    {
        var user = await GetCurrentUserAsync();
        var pet = await Project(petService.VisiblePets(user).AsNoTracking().Where(p => p.Id == id)).FirstOrDefaultAsync();
        return pet == null ? NotFoundProblem("Evcil hayvan bulunamadı.") : pet;
    }

    /// <summary>GET /api/pets/3/vaccinations - history, upcoming and overdue doses.</summary>
    [HttpGet("{id:int}/vaccinations")]
    public async Task<ActionResult<VaccinationScheduleDto>> GetVaccinations(int id)
    {
        var user = await GetCurrentUserAsync();
        var schedule = await vaccinationService.GetScheduleAsync(user, id);
        return schedule == null ? NotFoundProblem("Evcil hayvan bulunamadı.") : schedule;
    }

    private static IQueryable<PetDto> Project(IQueryable<Pet> pets) =>
        pets.Select(p => new PetDto(
            p.Id, p.Name, p.Species.ToString(), p.Breed, p.Sex.ToString(), p.BirthDate, p.WeightKg,
            p.MicrochipNo, p.OwnerId, p.Owner.FirstName + " " + p.Owner.LastName, p.IsActive));
}
