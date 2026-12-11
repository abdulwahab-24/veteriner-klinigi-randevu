using System.ComponentModel.DataAnnotations;
using VetClinic.Web.Models.Dtos;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Services;

namespace VetClinic.Web.Models.ViewModels;

/// <summary>
/// Booking page. Step 1 (GET): pet, service and date are chosen and the free slots are listed.
/// Step 2 (POST): one slot is chosen ("vetId|yyyy-MM-ddTHH:mm") and the booking is saved.
/// </summary>
public class AppointmentCreateViewModel
{
    [Required(ErrorMessage = "Evcil hayvan seçiniz.")]
    [Display(Name = "Evcil Hayvan")]
    public int? PetId { get; set; }

    [Required(ErrorMessage = "Hizmet seçiniz.")]
    [Display(Name = "Hizmet")]
    public int? ServiceId { get; set; }

    [Required(ErrorMessage = "Tarih seçiniz.")]
    [Display(Name = "Tarih")]
    public DateOnly? Date { get; set; }

    [Display(Name = "Hekim (isteğe bağlı)")]
    public int? VeterinarianId { get; set; }

    [Required(ErrorMessage = "Lütfen bir saat seçiniz.")]
    public string? Slot { get; set; }

    [StringLength(1000, ErrorMessage = "Not en fazla 1000 karakter olabilir.")]
    [Display(Name = "Şikayet / Not")]
    public string? Notes { get; set; }

    // Filled by the controller for display.
    public List<ServiceOptionViewModel> Services { get; set; } = [];
    public List<AvailableVeterinarianDto> AvailableVeterinarians { get; set; } = [];
    public bool Searched { get; set; }
}

public record ServiceOptionViewModel(int Id, string Name, int DurationMinutes, decimal Price);

/// <summary>
/// Reschedule page. Step 1 (GET): a new date (and optionally another veterinarian) is chosen and the
/// free slots are listed. Step 2 (POST): one slot is chosen ("vetId|yyyy-MM-ddTHH:mm") and saved.
/// Pet and service stay as booked; they are only shown.
/// </summary>
public class AppointmentEditViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Tarih seçiniz.")]
    [Display(Name = "Yeni tarih")]
    public DateOnly? Date { get; set; }

    [Display(Name = "Hekim (isteğe bağlı)")]
    public int? VeterinarianId { get; set; }

    [Required(ErrorMessage = "Lütfen bir saat seçiniz.")]
    public string? Slot { get; set; }

    // Filled by the controller for display.
    public string PetName { get; set; } = string.Empty;
    public string ServiceName { get; set; } = string.Empty;
    public int DurationMinutes { get; set; }
    public string CurrentVeterinarianName { get; set; } = string.Empty;
    public DateTime CurrentStart { get; set; }
    public bool CanChooseVeterinarian { get; set; }
    public List<AvailableVeterinarianDto> AvailableVeterinarians { get; set; } = [];
}

public class AppointmentDetailsViewModel
{
    public int Id { get; set; }
    public int PetId { get; set; }
    public string PetName { get; set; } = string.Empty;
    public Species Species { get; set; }
    public int OwnerId { get; set; }
    public string OwnerName { get; set; } = string.Empty;
    public string OwnerPhone { get; set; } = string.Empty;
    public int VeterinarianId { get; set; }
    public string VeterinarianName { get; set; } = string.Empty;
    public string ServiceName { get; set; } = string.Empty;
    public int DurationMinutes { get; set; }
    public decimal Price { get; set; }
    public DateTime StartDateTime { get; set; }
    public DateTime EndDateTime { get; set; }
    public AppointmentStatus Status { get; set; }
    public string? Notes { get; set; }
    public string? StatusReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public string CreatedByName { get; set; } = string.Empty;
    public DateTime? StatusChangedAt { get; set; }
    public string? StatusChangedByName { get; set; }
    public int? ExaminationId { get; set; }
    public AppointmentPermissions Permissions { get; set; } = new(false, false, false, false, false, false);
}

public class AppointmentStatusInput
{
    [StringLength(500, ErrorMessage = "Açıklama en fazla 500 karakter olabilir.")]
    public string? Reason { get; set; }
}
