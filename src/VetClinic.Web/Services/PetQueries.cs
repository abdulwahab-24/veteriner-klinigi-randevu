using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;

namespace VetClinic.Web.Services;

/// <summary>Reusable LINQ projection for pet list tables.</summary>
public static class PetQueries
{
    public static IQueryable<PetListItemViewModel> ToListItems(IQueryable<Pet> pets) =>
        pets.Select(p => new PetListItemViewModel
        {
            Id = p.Id,
            Name = p.Name,
            Species = p.Species,
            Breed = p.Breed,
            Sex = p.Sex,
            BirthDate = p.BirthDate,
            WeightKg = p.WeightKg,
            OwnerId = p.OwnerId,
            OwnerName = p.Owner.FirstName + " " + p.Owner.LastName,
            IsActive = p.IsActive
        });
}
