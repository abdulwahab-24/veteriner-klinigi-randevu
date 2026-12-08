using System.ComponentModel.DataAnnotations;

namespace VetClinic.Web.Models.ViewModels;

/// <summary>Examination note written by the veterinarian after an appointment.</summary>
public class ExaminationFormViewModel
{
    public int Id { get; set; }
    public int AppointmentId { get; set; }

    [Required(ErrorMessage = "Şikayet / anamnez zorunludur.")]
    [StringLength(1000, ErrorMessage = "En fazla 1000 karakter olabilir.")]
    [Display(Name = "Şikayet / Anamnez")]
    public string? Complaint { get; set; }

    [Required(ErrorMessage = "Tanı zorunludur.")]
    [StringLength(2000, ErrorMessage = "En fazla 2000 karakter olabilir.")]
    [Display(Name = "Tanı")]
    public string? Diagnosis { get; set; }

    [StringLength(2000, ErrorMessage = "En fazla 2000 karakter olabilir.")]
    [Display(Name = "Tedavi")]
    public string? Treatment { get; set; }

    [StringLength(2000, ErrorMessage = "En fazla 2000 karakter olabilir.")]
    [Display(Name = "Reçete")]
    public string? Prescription { get; set; }

    [Range(0.01, 999, ErrorMessage = "Kilo 0,01 ile 999 kg arasında olmalıdır.")]
    [Display(Name = "Kilo (kg)")]
    public decimal? WeightKg { get; set; }

    [Range(30, 45, ErrorMessage = "Vücut ısısı 30 ile 45 °C arasında olmalıdır.")]
    [Display(Name = "Vücut Isısı (°C)")]
    public decimal? Temperature { get; set; }

    [StringLength(2000, ErrorMessage = "En fazla 2000 karakter olabilir.")]
    [Display(Name = "Notlar")]
    public string? Notes { get; set; }

    // Display only.
    public string PetName { get; set; } = string.Empty;
    public string ServiceName { get; set; } = string.Empty;
    public DateTime AppointmentStart { get; set; }
}

public class ExaminationDetailsViewModel
{
    public int Id { get; set; }
    public int? AppointmentId { get; set; }
    public int PetId { get; set; }
    public string PetName { get; set; } = string.Empty;
    public string OwnerName { get; set; } = string.Empty;
    public int VeterinarianId { get; set; }
    public string VeterinarianName { get; set; } = string.Empty;
    public string? ServiceName { get; set; }
    public DateTime ExaminationDate { get; set; }
    public string? Complaint { get; set; }
    public string? Diagnosis { get; set; }
    public string? Treatment { get; set; }
    public string? Prescription { get; set; }
    public decimal? WeightKg { get; set; }
    public decimal? Temperature { get; set; }
    public string? Notes { get; set; }
    public bool CanEdit { get; set; }
    public bool CanDelete { get; set; }
}
