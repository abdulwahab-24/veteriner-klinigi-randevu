using System.ComponentModel.DataAnnotations;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Web.Models.Dtos;

// Data Transfer Objects returned by the REST API. Entities are never returned directly, so
// internal fields (user ids, password data, row versions) cannot leak.

public record ServiceDto(int Id, string Name, string? Description, decimal Price, int DurationMinutes);

public record WorkingHourDto(string Day, string Start, string End);

public record VeterinarianDto(
    int Id, string Name, string? Phone, List<string> Specialties, List<ServiceDto> Services,
    List<WorkingHourDto> WorkingHours, bool IsActive);

public record PetDto(
    int Id, string Name, string Species, string? Breed, string Sex, DateOnly? BirthDate, decimal? WeightKg,
    string? MicrochipNo, int OwnerId, string OwnerName, bool IsActive);

public record RevenueByServiceDto(string ServiceName, int CompletedAppointments, decimal TotalRevenue, decimal AveragePrice)
{
    public int TotalAppointments { get; init; }
    public int CancelledAppointments { get; init; }
    public decimal AverageRevenue => AveragePrice;
}

public record RevenueReportDto(DateOnly From, DateOnly To, decimal TotalRevenue, List<RevenueByServiceDto> Services);

public class CreateAppointmentRequest
{
    [Required(ErrorMessage = "petId zorunludur.")] public int? PetId { get; set; }
    [Required(ErrorMessage = "serviceId zorunludur.")] public int? ServiceId { get; set; }
    [Required(ErrorMessage = "veterinarianId zorunludur.")] public int? VeterinarianId { get; set; }

    /// <summary>Local Turkey time, e.g. "2026-12-21T10:30".</summary>
    [Required(ErrorMessage = "start zorunludur (örn. 2026-12-21T10:30).")] public DateTime? Start { get; set; }

    [StringLength(1000, ErrorMessage = "notes en fazla 1000 karakter olabilir.")] public string? Notes { get; set; }
}

public class ChangeAppointmentStatusRequest
{
    [Required(ErrorMessage = "status zorunludur (Approved, Rejected, Cancelled, Completed, NoShow).")] public AppointmentStatus? Status { get; set; }
    [StringLength(500, ErrorMessage = "reason en fazla 500 karakter olabilir.")] public string? Reason { get; set; }
}
