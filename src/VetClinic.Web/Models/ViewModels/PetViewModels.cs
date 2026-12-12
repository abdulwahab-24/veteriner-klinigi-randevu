using System.ComponentModel.DataAnnotations;
using VetClinic.Web.Models.Dtos;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Web.Models.ViewModels;

/// <summary>
/// Create/edit form for a pet. OwnerId is only used when the Admin fills the form;
/// for members the owner is always taken from the logged-in account on the server.
/// </summary>
public class PetFormViewModel : IValidatableObject
{
    public int Id { get; set; }

    [Display(Name = "Hayvan Sahibi")]
    public int? OwnerId { get; set; }

    [Required(ErrorMessage = "Ad zorunludur.")]
    [StringLength(50, ErrorMessage = "Ad en fazla 50 karakter olabilir.")]
    [Display(Name = "Adı")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Tür seçiniz.")]
    [Display(Name = "Türü")]
    public Species? Species { get; set; }

    [StringLength(50, ErrorMessage = "Irk en fazla 50 karakter olabilir.")]
    [Display(Name = "Irkı")]
    public string? Breed { get; set; }

    [Display(Name = "Cinsiyeti")]
    public PetSex Sex { get; set; } = PetSex.Unknown;

    [Required(ErrorMessage = "Doğum tarihi zorunludur.")]
    [DataType(DataType.Date)]
    [Display(Name = "Doğum Tarihi")]
    public DateOnly? BirthDate { get; set; }

    [Required(ErrorMessage = "Kilo zorunludur.")]
    [Range(typeof(decimal), "0.01", "999", ErrorMessage = "Kilo 0,01 ile 999 kg arasında olmalıdır.")]
    [Display(Name = "Kilo (kg)")]
    public decimal? WeightKg { get; set; }

    [StringLength(20, ErrorMessage = "Mikroçip numarası en fazla 20 karakter olabilir.")]
    [RegularExpression(@"^[0-9A-Za-z]*$", ErrorMessage = "Mikroçip numarası yalnızca harf ve rakam içerebilir.")]
    [Display(Name = "Mikroçip No")]
    public string? MicrochipNo { get; set; }

    [StringLength(1000, ErrorMessage = "Notlar en fazla 1000 karakter olabilir.")]
    [Display(Name = "Notlar")]
    public string? Notes { get; set; }

    [Display(Name = "Aktif")]
    public bool IsActive { get; set; } = true;

    /// <summary>Optional photo (JPEG, PNG or WebP, at most 2 MB); checked in PetPhotoStore.ReadAsync.</summary>
    [Display(Name = "Fotoğraf (isteğe bağlı)")]
    public IFormFile? Photo { get; set; }

    [Display(Name = "Fotoğrafı kaldır")]
    public bool RemovePhoto { get; set; }

    /// <summary>Filled by the controller: the pet already has a photo (edit page).</summary>
    public bool HasPhoto { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (BirthDate > today)
            yield return new ValidationResult("Doğum tarihi bugünden sonra olamaz.", [nameof(BirthDate)]);
        if (BirthDate < today.AddYears(-100))
            yield return new ValidationResult("Doğum tarihi 100 yıldan eski olamaz.", [nameof(BirthDate)]);
    }
}

public class PetListItemViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public Species Species { get; set; }
    public string? Breed { get; set; }
    public PetSex Sex { get; set; }
    public DateOnly? BirthDate { get; set; }
    public decimal? WeightKg { get; set; }
    public int OwnerId { get; set; }
    public string OwnerName { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}

public class PetDetailsViewModel
{
    public Pet Pet { get; set; } = null!;
    public bool CanEdit { get; set; }
    public bool CanAddMedicalRecords { get; set; }
    public bool HasPhoto { get; set; }
    public VaccinationScheduleDto Vaccinations { get; set; } = null!;
    public List<ExaminationRowViewModel> Examinations { get; set; } = [];
    public List<AppointmentRowViewModel> Appointments { get; set; } = [];
}

public class ExaminationRowViewModel
{
    public int Id { get; set; }
    public DateTime ExaminationDate { get; set; }
    public string PetName { get; set; } = string.Empty;
    public string VeterinarianName { get; set; } = string.Empty;
    public string? Complaint { get; set; }
    public string? Diagnosis { get; set; }
    public string? Treatment { get; set; }
}
