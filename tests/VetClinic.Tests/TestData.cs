using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Tests;

/// <summary>Small helpers that insert test rows directly into a test database.</summary>
public static class TestData
{
    public static async Task<ApplicationUser> UserAsync(VetClinicDbContext db, string email)
    {
        var user = new ApplicationUser
        {
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            FullName = email,
            CreatedAt = DateTime.Now,
            SecurityStamp = Guid.NewGuid().ToString()
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public static async Task<Owner> OwnerAsync(VetClinicDbContext db, string firstName, string? userId = null)
    {
        var owner = new Owner { FirstName = firstName, LastName = "Test", Phone = "05550000000", UserId = userId, CreatedAt = DateTime.Now };
        db.Owners.Add(owner);
        await db.SaveChangesAsync();
        return owner;
    }

    public static async Task<Pet> PetAsync(VetClinicDbContext db, Owner owner, string name, Species species = Species.Cat)
    {
        var pet = new Pet
        {
            OwnerId = owner.Id,
            Name = name,
            Species = species,
            BirthDate = new DateOnly(2022, 1, 1),
            WeightKg = 4,
            CreatedAt = DateTime.Now
        };
        db.Pets.Add(pet);
        await db.SaveChangesAsync();
        return pet;
    }

    public static async Task<Veterinarian> VeterinarianAsync(VetClinicDbContext db, string firstName)
    {
        var user = await UserAsync(db, $"{firstName.ToLowerInvariant()}.{Guid.NewGuid():N}@vet.test");
        var vet = new Veterinarian
        {
            UserId = user.Id,
            FirstName = firstName,
            LastName = "Hekim",
            LicenseNo = Guid.NewGuid().ToString("N")[..12],
            CreatedAt = DateTime.Now
        };
        db.Veterinarians.Add(vet);
        await db.SaveChangesAsync();
        return vet;
    }

    public static async Task<ClinicService> ServiceAsync(VetClinicDbContext db, string name, int minutes = 30, decimal price = 500)
    {
        var service = new ClinicService { Name = name, DurationMinutes = minutes, Price = price };
        db.ClinicServices.Add(service);
        await db.SaveChangesAsync();
        return service;
    }

    public static async Task<Appointment> AppointmentAsync(
        VetClinicDbContext db, Pet pet, Veterinarian vet, ClinicService service, DateTime start,
        AppointmentStatus status = AppointmentStatus.Pending, string? createdByUserId = null)
    {
        createdByUserId ??= (await UserAsync(db, $"creator.{Guid.NewGuid():N}@test")).Id;
        var appointment = new Appointment
        {
            PetId = pet.Id,
            VeterinarianId = vet.Id,
            ServiceId = service.Id,
            StartDateTime = start,
            EndDateTime = start.AddMinutes(service.DurationMinutes),
            Status = status,
            ServiceNameSnapshot = service.Name,
            ServiceDurationMinutesSnapshot = service.DurationMinutes,
            ServicePriceSnapshot = service.Price,
            CreatedAt = DateTime.Now,
            CreatedByUserId = createdByUserId
        };
        db.Appointments.Add(appointment);
        await db.SaveChangesAsync();
        return appointment;
    }

    public static async Task<Vaccination> VaccinationAsync(
        VetClinicDbContext db, Pet pet, Veterinarian vet, string name, DateTime administered, DateOnly? nextDue)
    {
        var vaccination = new Vaccination
        {
            PetId = pet.Id,
            VeterinarianId = vet.Id,
            VaccineName = name,
            AdministeredDate = administered,
            NextDueDate = nextDue,
            CreatedAt = DateTime.Now
        };
        db.Vaccinations.Add(vaccination);
        await db.SaveChangesAsync();
        return vaccination;
    }
}
