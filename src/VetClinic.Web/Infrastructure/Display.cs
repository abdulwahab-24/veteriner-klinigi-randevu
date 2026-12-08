using System.Globalization;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Web.Infrastructure;

/// <summary>Turkish formatting helpers used by the views (dates, money, status and species names).</summary>
public static class Display
{
    private static readonly CultureInfo Turkish = new("tr-TR");

    public static string Date(DateTime value) => value.ToString("dd.MM.yyyy", Turkish);
    public static string Date(DateOnly value) => value.ToString("dd.MM.yyyy", Turkish);
    public static string Date(DateOnly? value) => value.HasValue ? Date(value.Value) : "-";
    public static string DateAndTime(DateTime value) => value.ToString("dd.MM.yyyy HH:mm", Turkish);
    public static string DateAndTime(DateTime? value) => value.HasValue ? DateAndTime(value.Value) : "-";
    public static string Time(TimeOnly value) => value.ToString("HH:mm", Turkish);
    public static string DayName(DayOfWeek day) => Turkish.DateTimeFormat.GetDayName(day);
    public static string Money(decimal value) => value.ToString("N2", Turkish) + " ₺";
    public static string Weight(decimal? value) => value.HasValue ? value.Value.ToString("0.##", Turkish) + " kg" : "-";

    public static string StatusName(AppointmentStatus status) => status switch
    {
        AppointmentStatus.Pending => "Bekliyor",
        AppointmentStatus.Approved => "Onaylandı",
        AppointmentStatus.Rejected => "Reddedildi",
        AppointmentStatus.Completed => "Tamamlandı",
        AppointmentStatus.Cancelled => "İptal Edildi",
        AppointmentStatus.NoShow => "Gelmedi",
        _ => status.ToString()
    };

    /// <summary>Bootstrap colour used for each appointment status badge.</summary>
    public static string StatusColor(AppointmentStatus status) => status switch
    {
        AppointmentStatus.Pending => "warning",
        AppointmentStatus.Approved => "success",
        AppointmentStatus.Rejected => "danger",
        AppointmentStatus.Completed => "primary",
        _ => "secondary"
    };

    public static string SpeciesName(Species species) => species switch
    {
        Species.Dog => "Köpek",
        Species.Cat => "Kedi",
        Species.Bird => "Kuş",
        Species.Rabbit => "Tavşan",
        Species.Rodent => "Kemirgen",
        Species.Reptile => "Sürüngen",
        _ => "Diğer"
    };

    public static string SexName(PetSex sex) => sex switch
    {
        PetSex.Male => "Erkek",
        PetSex.Female => "Dişi",
        _ => "Bilinmiyor"
    };
}
