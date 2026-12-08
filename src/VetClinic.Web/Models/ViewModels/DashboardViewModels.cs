using VetClinic.Web.Models.Entities;

namespace VetClinic.Web.Models.ViewModels;

/// <summary>One appointment row shown in dashboard and list tables.</summary>
public class AppointmentRowViewModel
{
    public int Id { get; set; }
    public DateTime StartDateTime { get; set; }
    public string PetName { get; set; } = string.Empty;
    public string OwnerName { get; set; } = string.Empty;
    public string VeterinarianName { get; set; } = string.Empty;
    public string ServiceName { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public AppointmentStatus Status { get; set; }
}

public class AdminDashboardViewModel
{
    public int OwnerCount { get; set; }
    public int PetCount { get; set; }
    public int VeterinarianCount { get; set; }
    public int AppointmentCount { get; set; }
    public int PendingCount { get; set; }
    public int ApprovedCount { get; set; }
    public int RejectedCount { get; set; }
    public int CompletedCount { get; set; }
    public decimal CompletedRevenue { get; set; }
    public List<AppointmentRowViewModel> RecentAppointments { get; set; } = [];
}

public class VeterinarianDashboardViewModel
{
    public string VeterinarianName { get; set; } = string.Empty;
    public int TodayCount { get; set; }
    public int PendingCount { get; set; }
    public int UpcomingApprovedCount { get; set; }
    public List<AppointmentRowViewModel> TodayAppointments { get; set; } = [];
    public List<AppointmentRowViewModel> PendingAppointments { get; set; } = [];
}

public class MemberDashboardViewModel
{
    public string OwnerName { get; set; } = string.Empty;
    public int PetCount { get; set; }
    public List<AppointmentRowViewModel> UpcomingAppointments { get; set; } = [];
    public List<UpcomingVaccinationViewModel> UpcomingVaccinations { get; set; } = [];
}

public class UpcomingVaccinationViewModel
{
    public int PetId { get; set; }
    public string PetName { get; set; } = string.Empty;
    public string VaccineName { get; set; } = string.Empty;
    public DateOnly NextDueDate { get; set; }
}
