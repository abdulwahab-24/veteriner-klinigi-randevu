using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Infrastructure;
using VetClinic.Web.Models.Dtos;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Services;

namespace VetClinic.Web.Controllers.Api;

/// <summary>Appointments: list, read, book and change status. Same rules as the web pages.</summary>
[Route("api/appointments")]
public class AppointmentsApiController(
    CurrentUserService currentUserService,
    PetService petService,
    AppointmentService appointmentService) : ApiControllerBase(currentUserService)
{
    /// <summary>GET /api/appointments?status=Pending&amp;from=2026-12-01&amp;to=2026-12-31</summary>
    [HttpGet]
    public async Task<ActionResult<List<AppointmentDto>>> GetAppointments(AppointmentStatus? status, DateOnly? from, DateOnly? to)
    {
        if (from > to)
            return BadRequestProblem("'from' tarihi 'to' tarihinden sonra olamaz.");

        var user = await GetCurrentUserAsync();
        var query = appointmentService.VisibleAppointments(user);
        if (status != null)
            query = query.Where(a => a.Status == status);
        if (from != null)
            query = query.Where(a => a.StartDateTime >= from.Value.ToDateTime(TimeOnly.MinValue));
        if (to != null)
            query = query.Where(a => a.StartDateTime < to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue));

        var rows = await Project(query.OrderBy(a => a.StartDateTime).Take(500)).ToListAsync();
        return rows.Select(WithStatusText).ToList();
    }

    /// <summary>GET /api/appointments/12</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<AppointmentDto>> GetAppointment(int id)
    {
        var user = await GetCurrentUserAsync();
        var row = await Project(appointmentService.VisibleAppointments(user).Where(a => a.Id == id)).FirstOrDefaultAsync();
        return row == null ? NotFoundProblem("Randevu bulunamadı.") : WithStatusText(row);
    }

    /// <summary>
    /// POST /api/appointments - books a Pending appointment.
    /// 201 + Location header on success, 400 if the slot is not available, 404 if the pet is not the caller's.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<AppointmentDto>> Create(CreateAppointmentRequest request)
    {
        var user = await GetCurrentUserAsync();
        if (!user.IsAdmin && !user.IsMember)
            return Forbid();

        var pet = await petService.FindVisibleAsync(user, request.PetId!.Value);
        if (pet == null)
            return NotFoundProblem("Evcil hayvan bulunamadı.");

        var result = await appointmentService.BookAsync(
            new BookingRequest(pet.Id, request.ServiceId!.Value, request.VeterinarianId!.Value, request.Start!.Value, request.Notes),
            user.UserId);
        if (!result.Success)
            return BadRequestProblem(result.Error!);

        var created = await Project(appointmentService.VisibleAppointments(user).Where(a => a.Id == result.AppointmentId)).FirstAsync();
        return CreatedAtAction(nameof(GetAppointment), new { id = created.Id }, WithStatusText(created));
    }

    /// <summary>
    /// POST /api/appointments/12/status  { "status": "Approved" | "Rejected" | "Cancelled" | "Completed" | "NoShow", "reason": "..." }
    /// </summary>
    [HttpPost("{id:int}/status")]
    public async Task<ActionResult<AppointmentDto>> ChangeStatus(int id, ChangeAppointmentStatusRequest request)
    {
        var user = await GetCurrentUserAsync();
        if (!await appointmentService.VisibleAppointments(user).AnyAsync(a => a.Id == id))
            return NotFoundProblem("Randevu bulunamadı.");

        var error = await appointmentService.ChangeStatusAsync(user, id, request.Status!.Value, request.Reason);
        if (error != null)
            return BadRequestProblem(error);

        return await GetAppointment(id);
    }

    private static IQueryable<AppointmentDto> Project(IQueryable<Appointment> query) =>
        query.Select(a => new AppointmentDto(
            a.Id, a.PetId, a.Pet.Name, a.VeterinarianId, a.Veterinarian.FirstName + " " + a.Veterinarian.LastName,
            a.ServiceNameSnapshot, a.ServicePriceSnapshot, a.StartDateTime, a.EndDateTime,
            a.Status.ToString(), "", a.StatusReason));

    private static AppointmentDto WithStatusText(AppointmentDto dto) =>
        dto with { StatusText = Display.StatusName(Enum.Parse<AppointmentStatus>(dto.Status)) };
}
