using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Web.Data;

public class VetClinicDbContext(DbContextOptions<VetClinicDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Owner> Owners => Set<Owner>();
    public DbSet<Pet> Pets => Set<Pet>();
    public DbSet<Veterinarian> Veterinarians => Set<Veterinarian>();
    public DbSet<Specialty> Specialties => Set<Specialty>();
    public DbSet<VeterinarianSpecialty> VeterinarianSpecialties => Set<VeterinarianSpecialty>();
    public DbSet<ClinicService> ClinicServices => Set<ClinicService>();
    public DbSet<VeterinarianClinicService> VeterinarianClinicServices => Set<VeterinarianClinicService>();
    public DbSet<ClinicWorkingHour> ClinicWorkingHours => Set<ClinicWorkingHour>();
    public DbSet<VeterinarianAvailability> VeterinarianAvailabilities => Set<VeterinarianAvailability>();
    public DbSet<VeterinarianTimeOff> VeterinarianTimeOffs => Set<VeterinarianTimeOff>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<ExaminationRecord> ExaminationRecords => Set<ExaminationRecord>();
    public DbSet<Vaccination> Vaccinations => Set<Vaccination>();
    public DbSet<McpAccessToken> McpAccessTokens => Set<McpAccessToken>();

    // All date/time values are stored in local clinic time (Turkey); no conversion is needed.
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder); // Identity tables
        builder.ApplyConfigurationsFromAssembly(typeof(VetClinicDbContext).Assembly);
    }
}
