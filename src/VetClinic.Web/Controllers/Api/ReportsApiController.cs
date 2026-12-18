using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Infrastructure;
using VetClinic.Web.Models.Dtos;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Services;

namespace VetClinic.Web.Controllers.Api;

/// <summary>Clinic reports. Admin only (other users get 403).</summary>
[Route("api/reports")]
[Authorize(Roles = AppRoles.Admin, AuthenticationSchemes = ApiTokenAuthenticationHandler.SchemeName)]
public class ReportsApiController(VetClinicDbContext db, CurrentUserService currentUserService)
    : ApiControllerBase(currentUserService)
{
    /// <summary>
    /// GET /api/reports/revenue-by-service?from=2026-12-01&amp;to=2026-12-31
    /// Revenue of completed appointments grouped by service (LINQ GroupBy, executed in SQL).
    /// The price saved at booking time is used, so later price changes do not alter past revenue.
    /// Default period: the last 30 days.
    /// </summary>
    [HttpGet("revenue-by-service")]
    public async Task<ActionResult<RevenueReportDto>> RevenueByService(DateOnly? from, DateOnly? to)
    {
        var end = to ?? DateOnly.FromDateTime(DateTime.Today);
        var start = from ?? DateOnly.FromDayNumber(Math.Max(0, end.DayNumber - 30));
        if (start > end)
            return BadRequestProblem("'from' tarihi 'to' tarihinden sonra olamaz.");

        var rangeStart = start.ToDateTime(TimeOnly.MinValue);
        var rangeEnd = end.ToDateTime(TimeOnly.MaxValue);

        var groups = await db.Appointments.AsNoTracking()
            .Where(a => a.StartDateTime >= rangeStart && a.StartDateTime <= rangeEnd)
            .GroupBy(a => a.ServiceNameSnapshot)
            .Select(g => new
            {
                ServiceName = g.Key,
                TotalAppointments = g.Count(),
                CompletedAppointments = g.Count(a => a.Status == AppointmentStatus.Completed),
                CancelledAppointments = g.Count(a => a.Status == AppointmentStatus.Cancelled),
                Total = g.Where(a => a.Status == AppointmentStatus.Completed)
                    .Select(a => (decimal?)a.ServicePriceSnapshot).Sum() ?? 0m,
                Average = g.Where(a => a.Status == AppointmentStatus.Completed)
                    .Select(a => (decimal?)a.ServicePriceSnapshot).Average() ?? 0m
            })
            .OrderByDescending(g => g.Total)
            .ToListAsync();

        var services = groups
            .Select(g => new RevenueByServiceDto(g.ServiceName, g.CompletedAppointments, g.Total, Math.Round(g.Average, 2))
            {
                TotalAppointments = g.TotalAppointments,
                CancelledAppointments = g.CancelledAppointments
            })
            .ToList();
        return new RevenueReportDto(start, end, services.Sum(s => s.TotalRevenue), services);
    }
}
