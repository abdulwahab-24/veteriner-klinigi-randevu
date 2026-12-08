using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;

namespace VetClinic.Web.Services;

/// <summary>Reusable LINQ projection: turns appointment rows into the table row model used by the views.</summary>
public static class AppointmentQueries
{
    public static IQueryable<AppointmentRowViewModel> ToRows(IQueryable<Appointment> appointments) =>
        appointments.Select(a => new AppointmentRowViewModel
        {
            Id = a.Id,
            StartDateTime = a.StartDateTime,
            PetName = a.Pet.Name,
            OwnerName = a.Pet.Owner.FirstName + " " + a.Pet.Owner.LastName,
            VeterinarianName = a.Veterinarian.FirstName + " " + a.Veterinarian.LastName,
            ServiceName = a.ServiceNameSnapshot,
            Price = a.ServicePriceSnapshot,
            Status = a.Status
        });
}
