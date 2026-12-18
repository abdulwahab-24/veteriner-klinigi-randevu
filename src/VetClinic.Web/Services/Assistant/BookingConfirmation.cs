using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Dtos;

namespace VetClinic.Web.Services.Assistant;

public sealed record Offer(int PetId, string Pet, int ServiceId, string Service, int VetId, string Vet,
    DateTime Start, int Minutes, decimal Price, string? Notes = null)
{
    public string Summary => $"{Pet} · {Service}\n{Vet}\n{Start:dd.MM.yyyy HH:mm} – {Start.AddMinutes(Minutes):HH:mm} · {Minutes} dk · {Price:N2} ₺\nTalep durumu: Bekliyor";
}

// Capabilities are short lived, single use and bound to both identity and channel.
public sealed class ConfirmationStore(IMemoryCache cache)
{
    private readonly object gate = new();
    public Guid Issue(string user, string channel, Offer offer)
    {
        var id = Guid.NewGuid();
        cache.Set((user, channel, id), offer, TimeSpan.FromMinutes(5));
        return id;
    }

    public Offer? Take(string user, string channel, Guid id)
    {
        lock (gate)
        {
            var key = (user, channel, id);
            if (!cache.TryGetValue<Offer>(key, out var offer)) return null;
            cache.Remove(key);
            return offer;
        }
    }
}

public sealed class BookingConfirmation(VetClinicDbContext db, PetService pets, AppointmentService appointments)
{
    public async Task<BookingResult> CommitAsync(CurrentUser user, Offer offer)
    {
        if ((!user.IsMember && !user.IsAdmin) ||
            !await pets.VisiblePets(user).AnyAsync(p => p.Id == offer.PetId && p.IsActive && p.Name == offer.Pet))
            return BookingResult.Fail("Evcil hayvan bulunamadı.");

        var request = new BookingRequest(offer.PetId, offer.ServiceId, offer.VetId, offer.Start, offer.Notes);
        return await appointments.BookAsync(request, user.UserId, offer, user.IsAdmin ? null : user.OwnerId);
    }

    public async Task<Offer?> PreviewAsync(CurrentUser user, int petId, int serviceId, int vetId, DateTime start, string? notes)
    {
        if (start.Second != 0 || start.Millisecond != 0) return null;
        var pet = await pets.VisiblePets(user).Where(p => p.IsActive && p.Id == petId).Select(p => p.Name).SingleOrDefaultAsync();
        var service = await db.ClinicServices.AsNoTracking().SingleOrDefaultAsync(s => s.IsActive && s.Id == serviceId);
        if (pet == null || service == null) return null;
        var vets = await appointments.GetAvailableVeterinariansAsync(serviceId, DateOnly.FromDateTime(start), petId);
        var vet = vets.SingleOrDefault(v => v.VeterinarianId == vetId && v.Slots.Any(s => s.Start == start));
        return vet == null ? null : new Offer(petId, pet, serviceId, service.Name, vetId, vet.Name,
            start, service.DurationMinutes, service.Price, notes);
    }
}
