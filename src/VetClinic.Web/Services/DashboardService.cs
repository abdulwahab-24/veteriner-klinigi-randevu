using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;

namespace VetClinic.Web.Services;

/// <summary>Builds the statistics shown on the three role dashboards from real database data.</summary>
public class DashboardService(VetClinicDbContext db)
{
    public async Task<AdminDashboardViewModel> GetAdminDashboardAsync()
    {
        return new AdminDashboardViewModel
        {
            OwnerCount = await db.Owners.CountAsync(o => o.IsActive),
            PetCount = await db.Pets.CountAsync(p => p.IsActive),
            VeterinarianCount = await db.Veterinarians.CountAsync(v => v.IsActive),
            AppointmentCount = await db.Appointments.CountAsync(),
            PendingCount = await db.Appointments.CountAsync(a => a.Status == AppointmentStatus.Pending),
            ApprovedCount = await db.Appointments.CountAsync(a => a.Status == AppointmentStatus.Approved),
            RejectedCount = await db.Appointments.CountAsync(a => a.Status == AppointmentStatus.Rejected),
            CompletedCount = await db.Appointments.CountAsync(a => a.Status == AppointmentStatus.Completed),
            CompletedRevenue = await db.Appointments
                .Where(a => a.Status == AppointmentStatus.Completed)
                .SumAsync(a => (decimal?)a.ServicePriceSnapshot) ?? 0,
            RecentAppointments = await AppointmentQueries.ToRows(
                    db.Appointments.OrderByDescending(a => a.CreatedAt).Take(8))
                .ToListAsync()
        };
    }

    public async Task<VeterinarianDashboardViewModel> GetVeterinarianDashboardAsync(int veterinarianId)
    {
        var today = DateTime.Today;
        var tomorrow = today.AddDays(1);
        var mine = db.Appointments.Where(a => a.VeterinarianId == veterinarianId);

        return new VeterinarianDashboardViewModel
        {
            VeterinarianName = await db.Veterinarians
                .Where(v => v.Id == veterinarianId)
                .Select(v => v.FirstName + " " + v.LastName)
                .SingleAsync(),
            TodayCount = await mine.CountAsync(a => a.StartDateTime >= today && a.StartDateTime < tomorrow
                                                    && a.Status == AppointmentStatus.Approved),
            PendingCount = await mine.CountAsync(a => a.Status == AppointmentStatus.Pending),
            UpcomingApprovedCount = await mine.CountAsync(a => a.Status == AppointmentStatus.Approved
                                                               && a.StartDateTime >= DateTime.Now),
            TodayAppointments = await AppointmentQueries.ToRows(
                    mine.Where(a => a.StartDateTime >= today && a.StartDateTime < tomorrow
                                    && (a.Status == AppointmentStatus.Approved || a.Status == AppointmentStatus.Completed))
                        .OrderBy(a => a.StartDateTime))
                .ToListAsync(),
            PendingAppointments = await AppointmentQueries.ToRows(
                    mine.Where(a => a.Status == AppointmentStatus.Pending).OrderBy(a => a.StartDateTime).Take(10))
                .ToListAsync()
        };
    }

    public async Task<MemberDashboardViewModel> GetMemberDashboardAsync(int ownerId)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);

        return new MemberDashboardViewModel
        {
            OwnerName = await db.Owners
                .Where(o => o.Id == ownerId)
                .Select(o => o.FirstName + " " + o.LastName)
                .SingleAsync(),
            PetCount = await db.Pets.CountAsync(p => p.OwnerId == ownerId && p.IsActive),
            UpcomingAppointments = await AppointmentQueries.ToRows(
                    db.Appointments
                        .Where(a => a.Pet.OwnerId == ownerId && a.StartDateTime >= DateTime.Now
                                    && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Approved))
                        .OrderBy(a => a.StartDateTime)
                        .Take(5))
                .ToListAsync(),
            UpcomingVaccinations = await db.Vaccinations
                .Where(v => v.Pet.OwnerId == ownerId && v.NextDueDate != null && v.NextDueDate >= today)
                .OrderBy(v => v.NextDueDate)
                .Take(5)
                .Select(v => new UpcomingVaccinationViewModel
                {
                    PetId = v.PetId,
                    PetName = v.Pet.Name,
                    VaccineName = v.VaccineName,
                    NextDueDate = v.NextDueDate!.Value
                })
                .ToListAsync()
        };
    }
}
