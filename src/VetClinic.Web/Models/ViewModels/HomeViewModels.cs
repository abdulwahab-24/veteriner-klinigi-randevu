using VetClinic.Web.Models.Entities;

namespace VetClinic.Web.Models.ViewModels;

public class HomeViewModel
{
    public List<HomeServiceViewModel> Services { get; set; } = [];
    public List<HomeVeterinarianViewModel> Veterinarians { get; set; } = [];
    public List<ClinicWorkingHour> WorkingHours { get; set; } = [];
}

public class HomeServiceViewModel
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int DurationMinutes { get; set; }
    public decimal Price { get; set; }
}

public class HomeVeterinarianViewModel
{
    public string FullName { get; set; } = string.Empty;
    public List<string> Specialties { get; set; } = [];
}
