namespace VetClinic.Web.Models.Dtos;

/// <summary>
/// A pet's vaccination history and upcoming doses. Returned by the REST API and the MCP tool,
/// and also shown on the pet details page (one shared model, one shared query).
/// </summary>
public class VaccinationScheduleDto
{
    public int PetId { get; set; }
    public string PetName { get; set; } = string.Empty;
    public string Species { get; set; } = string.Empty;
    public string OwnerName { get; set; } = string.Empty;

    /// <summary>Every vaccine given so far, newest first.</summary>
    public List<VaccinationDto> History { get; set; } = [];

    /// <summary>Next doses that are due today or later, soonest first.</summary>
    public List<UpcomingDoseDto> Upcoming { get; set; } = [];

    /// <summary>Next doses whose date has passed without a newer dose of the same vaccine.</summary>
    public List<UpcomingDoseDto> Overdue { get; set; } = [];
}

public class VaccinationDto
{
    public int Id { get; set; }
    public string VaccineName { get; set; } = string.Empty;
    public DateTime AdministeredDate { get; set; }
    public DateOnly? NextDueDate { get; set; }
    public string VeterinarianName { get; set; } = string.Empty;
    public string? BatchNumber { get; set; }
    public string? Notes { get; set; }
}

public class UpcomingDoseDto
{
    public string VaccineName { get; set; } = string.Empty;
    public DateOnly DueDate { get; set; }
    public int DaysLeft { get; set; }
}
