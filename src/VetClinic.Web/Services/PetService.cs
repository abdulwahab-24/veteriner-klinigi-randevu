using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Web.Services;

/// <summary>
/// The single place that decides which pets a user may see or change.
/// Used by the MVC pages, the REST API and the MCP tools, so the rule is written only once.
/// </summary>
public class PetService(VetClinicDbContext db)
{
    /// <summary>
    /// Admin: all pets. Veterinarian: pets that have at least one appointment with him/her.
    /// Member: only his/her own pets. Anyone else: nothing.
    /// </summary>
    public IQueryable<Pet> VisiblePets(CurrentUser user)
    {
        if (user.IsAdmin)
            return db.Pets;

        if (user.IsVeterinarian)
            return db.Pets.Where(p => p.Appointments.Any(a => a.VeterinarianId == user.VeterinarianId));

        if (user.IsMember)
            return db.Pets.Where(p => p.OwnerId == user.OwnerId);

        return db.Pets.Where(p => false);
    }

    /// <summary>Returns the pet only if the user is allowed to see it; otherwise null (shown as 404).</summary>
    public Task<Pet?> FindVisibleAsync(CurrentUser user, int petId) =>
        VisiblePets(user).Include(p => p.Owner).FirstOrDefaultAsync(p => p.Id == petId);

    /// <summary>Only the Admin and the pet's own owner may edit or delete the pet record.</summary>
    public static bool CanEdit(CurrentUser user, Pet pet) =>
        user.IsAdmin || (user.IsMember && pet.OwnerId == user.OwnerId);

    /// <summary>A pet with medical or appointment history cannot be deleted; it can be made passive instead.</summary>
    public async Task<bool> HasHistoryAsync(int petId) =>
        await db.Appointments.AnyAsync(a => a.PetId == petId)
        || await db.Vaccinations.AnyAsync(v => v.PetId == petId)
        || await db.ExaminationRecords.AnyAsync(e => e.PetId == petId);
}
