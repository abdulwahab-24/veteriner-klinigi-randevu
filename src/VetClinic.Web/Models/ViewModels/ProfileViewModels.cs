using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace VetClinic.Web.Models.ViewModels;

/// <summary>
/// The member's own profile ("Profilim"). Only the fields a member may change are bound from the form;
/// the rules are the same as the Admin's owner form (OwnerFormViewModel). The e-mail is the login name,
/// so it is only shown and never read from the form.
/// </summary>
public class ProfileViewModel
{
    [Required(ErrorMessage = "Ad zorunludur.")]
    [StringLength(50, ErrorMessage = "Ad en fazla 50 karakter olabilir.")]
    [Display(Name = "Ad")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Soyad zorunludur.")]
    [StringLength(50, ErrorMessage = "Soyad en fazla 50 karakter olabilir.")]
    [Display(Name = "Soyad")]
    public string LastName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Telefon zorunludur.")]
    [RegularExpression(@"^[0-9 +()-]{10,20}$", ErrorMessage = "Geçerli bir telefon numarası girin (örn. 0555 123 45 67).")]
    [Display(Name = "Telefon")]
    public string Phone { get; set; } = string.Empty;

    [StringLength(300, ErrorMessage = "Adres en fazla 300 karakter olabilir.")]
    [Display(Name = "Adres")]
    public string? Address { get; set; }

    [BindNever]
    [Display(Name = "E-posta")]
    public string Email { get; set; } = string.Empty;
}
