namespace VetClinic.Web.Models.Dtos;

/// <summary>A free time slot (local Turkey time).</summary>
public record TimeSlotDto(DateTime Start, DateTime End);

/// <summary>A veterinarian who offers the service and still has free slots on the chosen day.</summary>
public record AvailableVeterinarianDto(int VeterinarianId, string Name, List<string> Specialties, List<TimeSlotDto> Slots);

/// <summary>What is needed to book an appointment. Used by the web form, the REST API and MCP.</summary>
public record BookingRequest(int PetId, int ServiceId, int VeterinarianId, DateTime Start, string? Notes);

/// <summary>Booking outcome: either the new appointment id or a Turkish error message.</summary>
public record BookingResult(bool Success, int? AppointmentId, string? Error)
{
    public static BookingResult Ok(int id) => new(true, id, null);
    public static BookingResult Fail(string error) => new(false, null, error);
}

public record AppointmentDto(
    int Id, int PetId, string PetName, int VeterinarianId, string VeterinarianName,
    string ServiceName, decimal Price, DateTime Start, DateTime End, string Status, string StatusText, string? StatusReason)
{
    public int DurationMinutes => (int)(End - Start).TotalMinutes;
}
