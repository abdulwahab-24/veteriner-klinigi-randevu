using System.ComponentModel.DataAnnotations;

namespace VetClinic.Web.Models.ViewModels;

public class VaccinationFormViewModel : IValidatableObject
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Evcil hayvan seçiniz.")]
    [Display(Name = "Evcil Hayvan")]
    public int? PetId { get; set; }

    /// <summary>Only used when the Admin fills the form; a veterinarian is always recorded as himself/herself.</summary>
    [Display(Name = "Uygulayan Hekim")]
    public int? VeterinarianId { get; set; }

    [Required(ErrorMessage = "Aşı adı zorunludur.")]
    [StringLength(100, ErrorMessage = "Aşı adı en fazla 100 karakter olabilir.")]
    [Display(Name = "Aşı Adı")]
    public string VaccineName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Uygulama tarihi zorunludur.")]
    [DataType(DataType.Date)]
    [Display(Name = "Uygulama Tarihi")]
    public DateTime? AdministeredDate { get; set; } = DateTime.Today;

    [DataType(DataType.Date)]
    [Display(Name = "Sonraki Doz Tarihi")]
    public DateOnly? NextDueDate { get; set; }

    [StringLength(50, ErrorMessage = "Seri numarası en fazla 50 karakter olabilir.")]
    [Display(Name = "Seri / Lot No")]
    public string? BatchNumber { get; set; }

    [StringLength(1000, ErrorMessage = "Notlar en fazla 1000 karakter olabilir.")]
    [Display(Name = "Notlar")]
    public string? Notes { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (AdministeredDate > DateTime.Today)
            yield return new ValidationResult("Uygulama tarihi bugünden sonra olamaz.", [nameof(AdministeredDate)]);

        if (AdministeredDate.HasValue && NextDueDate.HasValue
            && NextDueDate.Value <= DateOnly.FromDateTime(AdministeredDate.Value))
            yield return new ValidationResult("Sonraki doz tarihi uygulama tarihinden sonra olmalıdır.", [nameof(NextDueDate)]);
    }
}

public class VaccinationListItemViewModel
{
    public int Id { get; set; }
    public int PetId { get; set; }
    public string PetName { get; set; } = string.Empty;
    public string OwnerName { get; set; } = string.Empty;
    public string VaccineName { get; set; } = string.Empty;
    public DateTime AdministeredDate { get; set; }
    public DateOnly? NextDueDate { get; set; }
    public int VeterinarianId { get; set; }
    public string VeterinarianName { get; set; } = string.Empty;
}
