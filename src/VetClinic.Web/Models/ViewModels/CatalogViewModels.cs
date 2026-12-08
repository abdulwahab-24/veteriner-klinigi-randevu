using System.ComponentModel.DataAnnotations;

namespace VetClinic.Web.Models.ViewModels;

/// <summary>Create/edit form for a clinic service. Only these fields can be posted (no over-posting).</summary>
public class ServiceFormViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Hizmet adı zorunludur.")]
    [StringLength(100, ErrorMessage = "Hizmet adı en fazla 100 karakter olabilir.")]
    [Display(Name = "Hizmet Adı")]
    public string Name { get; set; } = string.Empty;

    [StringLength(500, ErrorMessage = "Açıklama en fazla 500 karakter olabilir.")]
    [Display(Name = "Açıklama")]
    public string? Description { get; set; }

    [Required(ErrorMessage = "Süre zorunludur.")]
    [Range(5, 480, ErrorMessage = "Süre 5 ile 480 dakika arasında olmalıdır.")]
    [Display(Name = "Süre (dakika)")]
    public int DurationMinutes { get; set; } = 30;

    [Required(ErrorMessage = "Ücret zorunludur.")]
    [Range(typeof(decimal), "0", "100000", ErrorMessage = "Ücret 0 ile 100.000 ₺ arasında olmalıdır.")]
    [Display(Name = "Ücret (₺)")]
    public decimal Price { get; set; }

    [Display(Name = "Aktif (randevuya açık)")]
    public bool IsActive { get; set; } = true;
}

public class SpecialtyFormViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Uzmanlık adı zorunludur.")]
    [StringLength(100, ErrorMessage = "Uzmanlık adı en fazla 100 karakter olabilir.")]
    [Display(Name = "Uzmanlık Adı")]
    public string Name { get; set; } = string.Empty;

    [Display(Name = "Aktif")]
    public bool IsActive { get; set; } = true;
}

public class ServiceListItemViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int DurationMinutes { get; set; }
    public decimal Price { get; set; }
    public bool IsActive { get; set; }
    public int VeterinarianCount { get; set; }
    public int AppointmentCount { get; set; }
}

public class SpecialtyListItemViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public int VeterinarianCount { get; set; }
}

/// <summary>One row of the weekly clinic working hours form.</summary>
public class WorkingHourFormViewModel
{
    public int Id { get; set; }
    public DayOfWeek DayOfWeek { get; set; }

    [Display(Name = "Açılış")]
    public TimeOnly OpenTime { get; set; }

    [Display(Name = "Kapanış")]
    public TimeOnly CloseTime { get; set; }

    [Display(Name = "Kapalı")]
    public bool IsClosed { get; set; }
}
