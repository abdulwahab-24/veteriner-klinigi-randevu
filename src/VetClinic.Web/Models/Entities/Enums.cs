using System.ComponentModel.DataAnnotations;

namespace VetClinic.Web.Models.Entities;

// [Display] gives each value its Turkish name in drop-down lists (Html.GetEnumSelectList).
// The values are stored in the database as text (e.g. "Dog"), so the names below can change freely.

public enum Species
{
    [Display(Name = "Köpek")] Dog,
    [Display(Name = "Kedi")] Cat,
    [Display(Name = "Kuş")] Bird,
    [Display(Name = "Tavşan")] Rabbit,
    [Display(Name = "Kemirgen")] Rodent,
    [Display(Name = "Sürüngen")] Reptile,
    [Display(Name = "Diğer")] Other
}

public enum PetSex
{
    [Display(Name = "Bilinmiyor")] Unknown,
    [Display(Name = "Erkek")] Male,
    [Display(Name = "Dişi")] Female
}

/// <summary>
/// Pending and Approved appointments block the veterinarian's and pet's time slot.
/// All other statuses release it.
/// </summary>
public enum AppointmentStatus
{
    [Display(Name = "Bekliyor")] Pending,
    [Display(Name = "Onaylandı")] Approved,
    [Display(Name = "Reddedildi")] Rejected,
    [Display(Name = "Tamamlandı")] Completed,
    [Display(Name = "İptal Edildi")] Cancelled,
    [Display(Name = "Gelmedi")] NoShow
}
