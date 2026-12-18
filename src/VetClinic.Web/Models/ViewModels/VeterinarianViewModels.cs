using System.ComponentModel.DataAnnotations;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Web.Models.ViewModels;

/// <summary>
/// Create/edit form for a veterinarian. On create, a login account (Veterinarian role) is
/// created with the given e-mail and password; on edit the e-mail cannot be changed.
/// </summary>
public class VeterinarianFormViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Ad zorunludur.")]
    [StringLength(50, ErrorMessage = "Ad en fazla 50 karakter olabilir.")]
    [Display(Name = "Ad")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Soyad zorunludur.")]
    [StringLength(50, ErrorMessage = "Soyad en fazla 50 karakter olabilir.")]
    [Display(Name = "Soyad")]
    public string LastName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Diploma / sicil numarası zorunludur.")]
    [StringLength(30, ErrorMessage = "Sicil numarası en fazla 30 karakter olabilir.")]
    [Display(Name = "Diploma / Sicil No")]
    public string LicenseNo { get; set; } = string.Empty;

    [RegularExpression(@"^[0-9 +()-]{10,20}$", ErrorMessage = "Geçerli bir telefon numarası girin.")]
    [Display(Name = "Telefon")]
    public string? Phone { get; set; }

    [Required(ErrorMessage = "E-posta zorunludur.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi girin.")]
    [Display(Name = "E-posta (giriş adı)")]
    public string Email { get; set; } = string.Empty;

    [StringLength(100, MinimumLength = 8, ErrorMessage = "Şifre en az 8 karakter olmalıdır.")]
    [DataType(DataType.Password)]
    [Display(Name = "Geçici Şifre")]
    public string? Password { get; set; }

    [Display(Name = "Aktif")]
    public bool IsActive { get; set; } = true;

    [Display(Name = "Uzmanlık Alanları")]
    public List<int> SelectedSpecialtyIds { get; set; } = [];

    [Display(Name = "Verebildiği Hizmetler")]
    public List<int> SelectedServiceIds { get; set; } = [];

    // Check-box options (filled by the controller, not posted back).
    public List<CheckboxOption> SpecialtyOptions { get; set; } = [];
    public List<CheckboxOption> ServiceOptions { get; set; } = [];
}

public record CheckboxOption(int Id, string Name);

public class VeterinarianListItemViewModel
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string LicenseNo { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string Email { get; set; } = string.Empty;
    public List<string> Specialties { get; set; } = [];
    public int ServiceCount { get; set; }
    public bool IsActive { get; set; }
}

public class VeterinarianDetailsViewModel
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string LicenseNo { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string Email { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public List<string> Specialties { get; set; } = [];
    public List<string> Services { get; set; } = [];
    public List<VeterinarianAvailability> Availabilities { get; set; } = [];
    public List<VeterinarianTimeOff> TimeOffs { get; set; } = [];
    public List<AppointmentRowViewModel> UpcomingAppointments { get; set; } = [];
    public AvailabilityFormViewModel NewAvailability { get; set; } = new();
    public TimeOffFormViewModel NewTimeOff { get; set; } = new();
}

public class AvailabilityFormViewModel
{
    [Display(Name = "Gün")]
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindRequired]
    public DayOfWeek DayOfWeek { get; set; } = DayOfWeek.Monday;

    [Required(ErrorMessage = "Başlangıç saati zorunludur.")]
    [Display(Name = "Başlangıç")]
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindRequired]
    public TimeOnly StartTime { get; set; } = new(9, 0);

    [Required(ErrorMessage = "Bitiş saati zorunludur.")]
    [Display(Name = "Bitiş")]
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindRequired]
    public TimeOnly EndTime { get; set; } = new(17, 0);
}

public class TimeOffFormViewModel
{
    [Required(ErrorMessage = "Başlangıç zorunludur.")]
    [Display(Name = "Başlangıç")]
    public DateTime? StartDateTime { get; set; }

    [Required(ErrorMessage = "Bitiş zorunludur.")]
    [Display(Name = "Bitiş")]
    public DateTime? EndDateTime { get; set; }

    [StringLength(200, ErrorMessage = "Açıklama en fazla 200 karakter olabilir.")]
    [Display(Name = "Açıklama")]
    public string? Reason { get; set; }
}

/// <summary>The signed-in veterinarian's own schedule ("Çalışma Saatlerim").</summary>
public class MyScheduleViewModel
{
    public VeterinarianDetailsViewModel Schedule { get; } = new();
    public string FullName { get; set; } = string.Empty;
    public List<string> Specialties { get; set; } = [];
    public List<string> Services { get; set; } = [];

    /// <summary>Monday to Sunday, always seven rows.</summary>
    public List<MyScheduleDayViewModel> Days { get; set; } = [];

    /// <summary>Time off that has not ended yet, earliest first.</summary>
    public List<TimeOffRowViewModel> TimeOffs { get; set; } = [];

    public bool HasWorkingHours => Days.Any(d => d.WorkingHours.Count > 0);
}

public class MyScheduleDayViewModel
{
    public DayOfWeek DayOfWeek { get; set; }

    /// <summary>Clinic opening hours; null when the clinic is closed that day.</summary>
    public TimeOnly? ClinicOpen { get; set; }
    public TimeOnly? ClinicClose { get; set; }
    public bool ClinicIsOpen => ClinicOpen.HasValue && ClinicClose.HasValue;

    public List<TimeRangeViewModel> WorkingHours { get; set; } = [];
}

public record TimeRangeViewModel(TimeOnly Start, TimeOnly End);

public record TimeOffRowViewModel(DateTime Start, DateTime End, string? Reason);
