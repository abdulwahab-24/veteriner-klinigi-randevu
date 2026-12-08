using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Web.Services;

/// <summary>
/// Who is making the request. Members are linked to an owner profile (OwnerId) and veterinarians
/// to a veterinarian profile (VeterinarianId). The services use this to return only the data the
/// user is allowed to see.
/// </summary>
public record CurrentUser(string UserId, bool IsAdmin, int? OwnerId, int? VeterinarianId)
{
    public bool IsVeterinarian => VeterinarianId.HasValue;
    public bool IsMember => OwnerId.HasValue;
}

public class CurrentUserService(VetClinicDbContext db)
{
    public async Task<CurrentUser> GetAsync(ClaimsPrincipal principal)
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new InvalidOperationException("The user is not signed in.");

        int? ownerId = null;
        if (principal.IsInRole(AppRoles.Member))
        {
            ownerId = await db.Owners
                .Where(o => o.UserId == userId)
                .Select(o => (int?)o.Id)
                .FirstOrDefaultAsync();
        }

        int? veterinarianId = null;
        if (principal.IsInRole(AppRoles.Veterinarian))
        {
            veterinarianId = await db.Veterinarians
                .Where(v => v.UserId == userId && v.IsActive)
                .Select(v => (int?)v.Id)
                .FirstOrDefaultAsync();
        }

        return new CurrentUser(userId, principal.IsInRole(AppRoles.Admin), ownerId, veterinarianId);
    }
}
