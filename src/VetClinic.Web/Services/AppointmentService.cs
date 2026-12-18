using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Dtos;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Web.Services;

/// <summary>
/// All scheduling rules: free slots, booking and status changes.
/// Used by the MVC pages, the REST API and the MCP tools so the rules exist only once.
///
/// A slot is free when it is
///   1. inside the clinic's opening hours for that day,
///   2. inside one of the veterinarian's weekly working blocks,
///   3. not during the veterinarian's time off,
///   4. not overlapping a Pending/Approved appointment of the veterinarian,
///   5. not overlapping a Pending/Approved appointment of the same pet,
///   6. in the future.
/// All times are local Turkey time.
/// </summary>
public class AppointmentService(VetClinicDbContext db)
{
    /// <summary>Slots start every 15 minutes (09:00, 09:15, ...).</summary>
    public const int SlotStepMinutes = 15;

    /// <summary>Appointments can be booked at most this many days ahead.</summary>
    public const int MaxDaysAhead = 90;

    public const string PastTimeMessage = "Geçmiş bir saat için randevu alınamaz.";

    private static readonly AppointmentStatus[] BlockingStatuses = [AppointmentStatus.Pending, AppointmentStatus.Approved];

    /// <summary>Admin: all appointments. Veterinarian: his/her own. Member: those of his/her pets.</summary>
    public IQueryable<Appointment> VisibleAppointments(CurrentUser user)
    {
        if (user.IsAdmin)
            return db.Appointments;
        if (user.IsVeterinarian)
            return db.Appointments.Where(a => a.VeterinarianId == user.VeterinarianId);
        if (user.IsMember)
            return db.Appointments.Where(a => a.Pet.OwnerId == user.OwnerId);
        return db.Appointments.Where(a => false);
    }

    /// <summary>
    /// Free slots of one veterinarian for one service on one day. When an appointment is being
    /// rescheduled, <paramref name="excludeAppointmentId"/> leaves its own current time out of the
    /// overlap check, so it can also be moved by a few minutes.
    /// </summary>
    public async Task<List<TimeSlotDto>> GetAvailableSlotsAsync(int veterinarianId, int serviceId, DateOnly date, int? petId = null,
                                                                int? excludeAppointmentId = null)
    {
        var service = await db.ClinicServices.AsNoTracking().FirstOrDefaultAsync(s => s.Id == serviceId && s.IsActive);
        if (service == null || !await OffersServiceAsync(veterinarianId, serviceId) || !IsBookableDate(date))
            return [];

        var day = await LoadDayAsync(veterinarianId, date, petId, excludeAppointmentId);
        var slots = new List<TimeSlotDto>();
        foreach (var window in day.Windows)
        {
            var start = date.ToDateTime(window.Start);
            var windowEnd = date.ToDateTime(window.End);
            for (; start.AddMinutes(service.DurationMinutes) <= windowEnd; start = start.AddMinutes(SlotStepMinutes))
            {
                var end = start.AddMinutes(service.DurationMinutes);
                if (CheckSlot(day, start, end) == null)
                    slots.Add(new TimeSlotDto(start, end));
            }
        }
        return slots;
    }

    /// <summary>Active veterinarians who offer the service, each with the free slots on that day.</summary>
    public async Task<List<AvailableVeterinarianDto>> GetAvailableVeterinariansAsync(int serviceId, DateOnly date, int? petId = null,
                                                                                    int? excludeAppointmentId = null)
    {
        var vets = await db.Veterinarians.AsNoTracking()
            .Where(v => v.IsActive && v.Services.Any(s => s.ServiceId == serviceId && s.IsActive))
            .OrderBy(v => v.FirstName).ThenBy(v => v.LastName)
            .Select(v => new
            {
                v.Id,
                Name = v.FirstName + " " + v.LastName,
                Specialties = v.Specialties.Select(s => s.Specialty.Name).ToList()
            })
            .ToListAsync();

        var result = new List<AvailableVeterinarianDto>();
        foreach (var vet in vets)
        {
            var slots = await GetAvailableSlotsAsync(vet.Id, serviceId, date, petId, excludeAppointmentId);
            if (slots.Count > 0)
                result.Add(new AvailableVeterinarianDto(vet.Id, vet.Name, vet.Specialties, slots));
        }
        return result;
    }

    /// <summary>
    /// Books a Pending appointment. Every rule is checked again on the server (the form may be old or
    /// tampered with). The caller must already have checked that the user may book for this pet.
    ///
    /// Concurrency: inside the transaction an exclusive application lock is taken for the veterinarian
    /// and for the pet (always in that order, so two requests cannot deadlock). A second request for
    /// the same veterinarian or pet waits until the first one has committed and then sees its
    /// appointment in the overlap check, so overlapping intervals can never both be saved.
    /// </summary>
    public async Task<BookingResult> BookAsync(BookingRequest request, string userId,
        Assistant.Offer? confirmed = null, int? requiredOwnerId = null)
    {
        var pet = await db.Pets.FirstOrDefaultAsync(p => p.Id == request.PetId);
        if (pet == null || !pet.IsActive)
            return BookingResult.Fail("Evcil hayvan bulunamadı veya pasif durumda.");

        var service = await db.ClinicServices.FirstOrDefaultAsync(s => s.Id == request.ServiceId);
        if (service == null || !service.IsActive)
            return BookingResult.Fail("Seçilen hizmet şu anda verilmiyor.");

        if (!await db.Veterinarians.AnyAsync(v => v.Id == request.VeterinarianId && v.IsActive))
            return BookingResult.Fail("Seçilen hekim bulunamadı.");
        if (!await OffersServiceAsync(request.VeterinarianId, request.ServiceId))
            return BookingResult.Fail("Seçilen hekim bu hizmeti vermiyor.");

        var start = new DateTime(request.Start.Year, request.Start.Month, request.Start.Day,
                                 request.Start.Hour, request.Start.Minute, 0, DateTimeKind.Unspecified);
        if (DateError(DateOnly.FromDateTime(start)) is { } dateError)
            return BookingResult.Fail(dateError);
        var end = start.AddMinutes(service.DurationMinutes);
        if (start.Minute % SlotStepMinutes != 0)
            return BookingResult.Fail($"Randevu saati {SlotStepMinutes} dakikalık aralıklarla seçilmelidir.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        await LockAsync($"vet-{request.VeterinarianId}");
        await LockAsync($"pet-{request.PetId}");

        if (confirmed != null)
        {
            // Compare fresh values after taking the booking locks, bypassing tracked entities.
            if (!await db.Pets.AnyAsync(p => p.Id == request.PetId && p.IsActive && p.Name == confirmed.Pet &&
                    (requiredOwnerId == null || p.OwnerId == requiredOwnerId)) ||
                !await db.ClinicServices.AnyAsync(s => s.Id == request.ServiceId && s.IsActive &&
                    s.Name == confirmed.Service && s.Price == confirmed.Price && s.DurationMinutes == confirmed.Minutes) ||
                !await db.Veterinarians.AnyAsync(v => v.Id == request.VeterinarianId && v.IsActive &&
                    v.FirstName + " " + v.LastName == confirmed.Vet) ||
                !await OffersServiceAsync(request.VeterinarianId, request.ServiceId) ||
                service.Price != confirmed.Price || service.DurationMinutes != confirmed.Minutes)
                return BookingResult.Fail("Randevu bilgileri değişti. Lütfen yeniden saat seçin.");
        }

        // Checked again after the locks: now nobody else can book this vet or pet until we commit.
        var day = await LoadDayAsync(request.VeterinarianId, DateOnly.FromDateTime(start), request.PetId);
        var error = CheckSlot(day, start, end);
        if (error != null)
            return BookingResult.Fail(error);

        var appointment = new Appointment
        {
            PetId = pet.Id,
            VeterinarianId = request.VeterinarianId,
            ServiceId = service.Id,
            StartDateTime = start,
            EndDateTime = end,
            Status = AppointmentStatus.Pending,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            ServiceNameSnapshot = service.Name,
            ServiceDurationMinutesSnapshot = service.DurationMinutes,
            ServicePriceSnapshot = service.Price,
            CreatedAt = DateTime.Now,
            CreatedByUserId = userId
        };
        db.Appointments.Add(appointment);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return BookingResult.Ok(appointment.Id);
    }

    /// <summary>
    /// Exclusive lock that lives until the current transaction ends. Also used when time off is added,
    /// so a booking and a time-off entry for the same veterinarian cannot cross each other.
    /// </summary>
    public async Task LockAsync(string resource)
    {
        var result = await db.Database
            .SqlQuery<int>($"DECLARE @r int; EXEC @r = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000; SELECT @r AS [Value]")
            .ToListAsync();
        if (result.Single() < 0)
            throw new TimeoutException("Randevu sistemi şu anda yoğun, lütfen tekrar deneyin.");
    }

    // ----- Status changes -----

    /// <summary>What the user may do with this appointment right now (used for the buttons and the checks).</summary>
    public static AppointmentPermissions GetPermissions(CurrentUser user, Appointment appointment, int ownerIdOfPet)
    {
        var now = DateTime.Now;
        var isOwnVet = user.IsVeterinarian && appointment.VeterinarianId == user.VeterinarianId;
        var isStaff = user.IsAdmin || isOwnVet;
        var isOwner = user.IsMember && ownerIdOfPet == user.OwnerId;
        var upcoming = appointment.StartDateTime > now;
        var status = appointment.Status;

        return new AppointmentPermissions(
            CanApprove: isStaff && status == AppointmentStatus.Pending && upcoming,
            CanReject: isStaff && status == AppointmentStatus.Pending,
            CanCancel: (isStaff || isOwner) && upcoming
                       && (status == AppointmentStatus.Pending || status == AppointmentStatus.Approved),
            CanReschedule: (isStaff || isOwner) && upcoming
                       && (status == AppointmentStatus.Pending || status == AppointmentStatus.Approved),
            CanComplete: isStaff && status == AppointmentStatus.Approved && !upcoming,
            CanMarkNoShow: isStaff && status == AppointmentStatus.Approved && !upcoming,
            CanAddExamination: isStaff && !user.IsAdmin
                       && (status == AppointmentStatus.Approved || status == AppointmentStatus.Completed) && !upcoming);
    }

    /// <summary>
    /// Changes the status if the transition is allowed for this user. RowVersion protects against two
    /// people changing the same appointment at the same moment (the second one gets an error).
    /// Returns null on success, otherwise a Turkish error message.
    /// </summary>
    public async Task<string?> ChangeStatusAsync(CurrentUser user, int appointmentId, AppointmentStatus newStatus, string? reason)
    {
        var appointment = await db.Appointments.Include(a => a.Pet).FirstOrDefaultAsync(a => a.Id == appointmentId);
        if (appointment == null)
            return "Randevu bulunamadı.";

        var can = GetPermissions(user, appointment, appointment.Pet.OwnerId);
        var allowed = newStatus switch
        {
            AppointmentStatus.Approved => can.CanApprove,
            AppointmentStatus.Rejected => can.CanReject,
            AppointmentStatus.Cancelled => can.CanCancel,
            AppointmentStatus.Completed => can.CanComplete,
            AppointmentStatus.NoShow => can.CanMarkNoShow,
            _ => false
        };
        if (!allowed)
            return "Bu randevu için bu işlem yapılamaz.";
        if (newStatus == AppointmentStatus.Rejected && string.IsNullOrWhiteSpace(reason))
            return "Reddetme nedeni yazılmalıdır.";

        appointment.Status = newStatus;
        appointment.StatusReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        appointment.StatusChangedAt = DateTime.Now;
        appointment.StatusChangedByUserId = user.UserId;

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return "Randevu bu sırada başka biri tarafından değiştirildi. Sayfayı yenileyip tekrar deneyin.";
        }
        return null;
    }

    // ----- Reschedule (edit) -----

    /// <summary>
    /// Moves a Pending or Approved future appointment to a new time, optionally to another veterinarian
    /// who offers the same service. Every booking rule is checked again, with the same locks as
    /// BookAsync, so a moved appointment can never overlap another one of the veterinarian or the pet.
    /// The appointment's own current time is not counted as busy. The service, its duration and price
    /// stay as booked. A moved appointment needs approval again, so its status goes back to Pending.
    /// A veterinarian may only move his/her own appointments within his/her own schedule.
    /// Returns null on success, otherwise a Turkish error message.
    /// </summary>
    public async Task<string?> RescheduleAsync(CurrentUser user, int appointmentId, int veterinarianId, DateTime newStart)
    {
        var appointment = await db.Appointments.Include(a => a.Pet).FirstOrDefaultAsync(a => a.Id == appointmentId);
        if (appointment == null)
            return "Randevu bulunamadı.";
        if (!GetPermissions(user, appointment, appointment.Pet.OwnerId).CanReschedule)
            return "Bu randevu değiştirilemez.";
        if (!user.IsAdmin && user.IsVeterinarian && veterinarianId != appointment.VeterinarianId)
            return "Randevuyu yalnızca kendi takviminizde değiştirebilirsiniz.";

        if (!await db.ClinicServices.AnyAsync(s => s.Id == appointment.ServiceId && s.IsActive))
            return "Bu hizmet şu anda verilmiyor; randevu değiştirilemez.";
        if (!await OffersServiceAsync(veterinarianId, appointment.ServiceId))
            return "Seçilen hekim bu hizmeti vermiyor.";

        var start = new DateTime(newStart.Year, newStart.Month, newStart.Day, newStart.Hour, newStart.Minute, 0, DateTimeKind.Unspecified);
        var end = start.AddMinutes(appointment.ServiceDurationMinutesSnapshot);
        if (start.Minute % SlotStepMinutes != 0)
            return $"Randevu saati {SlotStepMinutes} dakikalık aralıklarla seçilmelidir.";
        if (DateError(DateOnly.FromDateTime(start)) is { } dateError)
            return dateError;
        if (start == appointment.StartDateTime && veterinarianId == appointment.VeterinarianId)
            return "Yeni saat mevcut randevu saati ile aynı.";

        await using var transaction = await db.Database.BeginTransactionAsync();
        await LockAsync($"vet-{veterinarianId}");
        await LockAsync($"pet-{appointment.PetId}");

        // Checked again after the locks, without the appointment's own current time.
        var day = await LoadDayAsync(veterinarianId, DateOnly.FromDateTime(start), appointment.PetId, appointment.Id);
        var error = CheckSlot(day, start, end);
        if (error != null)
            return error;

        appointment.VeterinarianId = veterinarianId;
        appointment.StartDateTime = start;
        appointment.EndDateTime = end;
        appointment.Status = AppointmentStatus.Pending;
        appointment.StatusReason = "Randevu yeniden planlandı.";
        appointment.StatusChangedAt = DateTime.Now;
        appointment.StatusChangedByUserId = user.UserId;

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return "Randevu bu sırada başka biri tarafından değiştirildi. Sayfayı yenileyip tekrar deneyin.";
        }
        await transaction.CommitAsync();
        return null;
    }

    // ----- Helpers -----

    /// <summary>Why the day cannot be booked (in the past or too far ahead), or null when it can.</summary>
    private static string? DateError(DateOnly date)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (date < today)
            return PastTimeMessage;
        if (date > today.AddDays(MaxDaysAhead))
            return $"Randevu bugünden itibaren en fazla {MaxDaysAhead} gün sonrası için alınabilir.";
        return null;
    }

    private static bool IsBookableDate(DateOnly date)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        return date >= today && date <= today.AddDays(MaxDaysAhead);
    }

    private Task<bool> OffersServiceAsync(int veterinarianId, int serviceId) =>
        db.VeterinarianClinicServices.AnyAsync(x => x.VeterinarianId == veterinarianId && x.ServiceId == serviceId && x.IsActive
                                                    && x.Veterinarian.IsActive);

    /// <summary>Everything needed to judge slots on one day, loaded with a few small queries.</summary>
    private async Task<DaySchedule> LoadDayAsync(int veterinarianId, DateOnly date, int? petId, int? excludeAppointmentId = null)
    {
        var dayStart = date.ToDateTime(TimeOnly.MinValue);
        var dayEnd = dayStart.AddDays(1);
        var schedule = new DaySchedule();

        var clinic = await db.ClinicWorkingHours.AsNoTracking().FirstOrDefaultAsync(h => h.DayOfWeek == date.DayOfWeek);
        if (clinic != null && !clinic.IsClosed)
        {
            var blocks = await db.VeterinarianAvailabilities
                .AsNoTracking()
                .Where(a => a.VeterinarianId == veterinarianId && a.DayOfWeek == date.DayOfWeek)
                .OrderBy(a => a.StartTime)
                .ToListAsync();
            foreach (var block in blocks)
            {
                // Working block cut to the clinic's opening hours.
                var start = block.StartTime > clinic.OpenTime ? block.StartTime : clinic.OpenTime;
                var end = block.EndTime < clinic.CloseTime ? block.EndTime : clinic.CloseTime;
                if (start < end)
                    schedule.Windows.Add((start, end));
            }
        }

        schedule.TimeOff = await db.VeterinarianTimeOffs
            .AsNoTracking()
            .Where(t => t.VeterinarianId == veterinarianId && t.StartDateTime < dayEnd && t.EndDateTime > dayStart)
            .Select(t => new Interval(t.StartDateTime, t.EndDateTime))
            .ToListAsync();

        schedule.VeterinarianBusy = await db.Appointments
            .AsNoTracking()
            .Where(a => a.VeterinarianId == veterinarianId && BlockingStatuses.Contains(a.Status)
                        && a.StartDateTime < dayEnd && a.EndDateTime > dayStart
                        && a.Id != excludeAppointmentId)
            .Select(a => new Interval(a.StartDateTime, a.EndDateTime))
            .ToListAsync();

        if (petId != null)
        {
            schedule.PetBusy = await db.Appointments
                .AsNoTracking()
                .Where(a => a.PetId == petId && BlockingStatuses.Contains(a.Status)
                            && a.StartDateTime < dayEnd && a.EndDateTime > dayStart
                            && a.Id != excludeAppointmentId)
                .Select(a => new Interval(a.StartDateTime, a.EndDateTime))
                .ToListAsync();
        }
        return schedule;
    }

    /// <summary>Returns null if [start, end) is free, otherwise the reason in Turkish.</summary>
    private static string? CheckSlot(DaySchedule day, DateTime start, DateTime end)
    {
        if (start <= DateTime.Now)
            return PastTimeMessage;

        var from = TimeOnly.FromDateTime(start);
        var to = TimeOnly.FromDateTime(end);
        if (end.Date != start.Date || !day.Windows.Any(w => w.Start <= from && to <= w.End))
            return "Seçilen saat hekimin çalışma saatleri dışında.";

        // Two intervals overlap when each one starts before the other ends.
        if (day.TimeOff.Any(t => t.Start < end && start < t.End))
            return "Hekim bu saatte izinli.";
        if (day.VeterinarianBusy.Any(b => b.Start < end && start < b.End))
            return "Bu saat aralığında hekimin başka bir randevusu var.";
        if (day.PetBusy.Any(b => b.Start < end && start < b.End))
            return "Evcil hayvanınızın bu saat aralığında başka bir randevusu var.";

        return null;
    }

    // ----- Delete (Admin only; the role is checked by the controller) -----

    public const string DeleteBlockedByExamination =
        "Bu randevuya bağlı bir muayene kaydı var. Tıbbi geçmişin eksiksiz kalması için randevu silinemez.";

    /// <summary>Why the appointment cannot be deleted, or null when it can.</summary>
    public async Task<string?> GetDeleteBlockedReasonAsync(int appointmentId) =>
        await db.ExaminationRecords.AnyAsync(e => e.AppointmentId == appointmentId)
            ? DeleteBlockedByExamination
            : null;

    /// <summary>
    /// Deletes an appointment permanently. An appointment with an examination record is kept, so the
    /// medical history stays complete. Nothing else references an appointment.
    /// </summary>
    public async Task<AppointmentDeleteResult> DeleteAsync(int appointmentId)
    {
        var appointment = await db.Appointments.FindAsync(appointmentId);
        if (appointment == null)
            return AppointmentDeleteResult.NotFound;
        if (await GetDeleteBlockedReasonAsync(appointmentId) != null)
            return AppointmentDeleteResult.HasExamination;

        db.Appointments.Remove(appointment);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Something changed between the check and the delete: an examination was added (the Restrict
            // foreign key stops the delete) or another admin deleted the appointment first.
            db.ChangeTracker.Clear();
            if (await db.ExaminationRecords.AnyAsync(e => e.AppointmentId == appointmentId))
                return AppointmentDeleteResult.HasExamination;
            if (!await db.Appointments.AnyAsync(a => a.Id == appointmentId))
                return AppointmentDeleteResult.NotFound;
            throw;
        }
        return AppointmentDeleteResult.Deleted;
    }

    private record Interval(DateTime Start, DateTime End);

    private class DaySchedule
    {
        public List<(TimeOnly Start, TimeOnly End)> Windows { get; } = [];
        public List<Interval> TimeOff { get; set; } = [];
        public List<Interval> VeterinarianBusy { get; set; } = [];
        public List<Interval> PetBusy { get; set; } = [];
    }
}

public record AppointmentPermissions(
    bool CanApprove, bool CanReject, bool CanCancel, bool CanComplete, bool CanMarkNoShow, bool CanAddExamination,
    bool CanReschedule = false)
{
    public bool Any => CanApprove || CanReject || CanCancel || CanComplete || CanMarkNoShow || CanAddExamination || CanReschedule;
}

public enum AppointmentDeleteResult
{
    Deleted,
    NotFound,
    HasExamination
}
