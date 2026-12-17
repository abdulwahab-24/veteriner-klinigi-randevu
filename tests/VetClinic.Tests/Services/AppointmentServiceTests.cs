using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Dtos;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Services;

namespace VetClinic.Tests.Services;

/// <summary>Scheduling rules and concurrent booking, against a real (temporary) SQL Server database.</summary>
public class AppointmentServiceTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    /// <summary>A Monday at least 3 days ahead, so every test slot is in the future.</summary>
    private static readonly DateOnly Monday = NextMonday();

    private static DateOnly NextMonday()
    {
        var day = DateOnly.FromDateTime(DateTime.Today.AddDays(3));
        while (day.DayOfWeek != DayOfWeek.Monday)
            day = day.AddDays(1);
        return day;
    }

    private static DateTime At(int hour, int minute = 0) => Monday.ToDateTime(new TimeOnly(hour, minute));

    /// <summary>A vet who works Monday 09:00-12:00 and offers one 30-minute service, plus a pet.</summary>
    private async Task<(Veterinarian Vet, ClinicService Service, Pet Pet, Owner Owner)> ArrangeAsync(VetClinicDbContext db, int minutes = 30)
    {
        if (!await db.ClinicWorkingHours.AnyAsync())
        {
            foreach (var day in Enum.GetValues<DayOfWeek>())
                db.ClinicWorkingHours.Add(new ClinicWorkingHour
                {
                    DayOfWeek = day,
                    OpenTime = new TimeOnly(9, 0),
                    CloseTime = new TimeOnly(18, 0),
                    IsClosed = day == DayOfWeek.Sunday
                });
            await db.SaveChangesAsync();
        }

        var vet = await TestData.VeterinarianAsync(db, "Ali");
        var service = await TestData.ServiceAsync(db, "Hizmet-" + Guid.NewGuid().ToString("N")[..8], minutes);
        db.VeterinarianClinicServices.Add(new VeterinarianClinicService { VeterinarianId = vet.Id, ServiceId = service.Id });
        db.VeterinarianAvailabilities.Add(new VeterinarianAvailability
        {
            VeterinarianId = vet.Id, DayOfWeek = DayOfWeek.Monday, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(12, 0)
        });
        await db.SaveChangesAsync();

        var owner = await TestData.OwnerAsync(db, "Ayşe");
        var pet = await TestData.PetAsync(db, owner, "Pamuk");
        return (vet, service, pet, owner);
    }

    [Fact]
    public async Task Slots_RespectWorkingHours_Appointments_AndTimeOff()
    {
        await using var db = database.CreateContext();
        var (vet, service, pet, _) = await ArrangeAsync(db);
        var otherPet = await TestData.PetAsync(db, await TestData.OwnerAsync(db, "Mehmet"), "Karabaş");
        await TestData.AppointmentAsync(db, otherPet, vet, service, At(10)); // 10:00-10:30 taken
        db.VeterinarianTimeOffs.Add(new VeterinarianTimeOff { VeterinarianId = vet.Id, StartDateTime = At(11), EndDateTime = At(12) });
        await db.SaveChangesAsync();

        var slots = await new AppointmentService(db).GetAvailableSlotsAsync(vet.Id, service.Id, Monday, pet.Id);
        var starts = slots.Select(s => s.Start.ToString("HH:mm")).ToList();

        Assert.Equal(["09:00", "09:15", "09:30", "10:30"], starts);
    }

    [Fact]
    public async Task Slots_AreEmpty_OnClosedDay_AndForServiceNotOffered()
    {
        await using var db = database.CreateContext();
        var (vet, service, _, _) = await ArrangeAsync(db);
        var otherService = await TestData.ServiceAsync(db, "Başka-" + Guid.NewGuid().ToString("N")[..8]);
        var appointmentService = new AppointmentService(db);

        Assert.Empty(await appointmentService.GetAvailableSlotsAsync(vet.Id, service.Id, Monday.AddDays(-1))); // Sunday
        Assert.Empty(await appointmentService.GetAvailableSlotsAsync(vet.Id, otherService.Id, Monday));
        Assert.Empty(await appointmentService.GetAvailableSlotsAsync(vet.Id, service.Id, Monday.AddDays(1))); // vet does not work Tuesday
    }

    [Fact]
    public async Task Book_CreatesPendingAppointment_WithSnapshotsAndDuration()
    {
        await using var db = database.CreateContext();
        var (vet, service, pet, _) = await ArrangeAsync(db, minutes: 45);
        var user = await TestData.UserAsync(db, $"u.{Guid.NewGuid():N}@test");

        var result = await new AppointmentService(db).BookAsync(new BookingRequest(pet.Id, service.Id, vet.Id, At(9, 30), "Kontrol"), user.Id);

        Assert.True(result.Success, result.Error);
        var saved = await db.Appointments.AsNoTracking().SingleAsync(a => a.Id == result.AppointmentId);
        Assert.Equal(AppointmentStatus.Pending, saved.Status);
        Assert.Equal(At(10, 15), saved.EndDateTime);
        Assert.Equal(service.Name, saved.ServiceNameSnapshot);
        Assert.Equal(45, saved.ServiceDurationMinutesSnapshot);
    }

    [Theory]
    [InlineData(8, 30, "çalışma saatleri dışında")]   // before the vet starts
    [InlineData(11, 45, "çalışma saatleri dışında")]  // 11:45 + 30 min ends after 12:00
    [InlineData(9, 10, "15 dakikalık")]               // not on the 15-minute grid
    public async Task Book_RejectsInvalidTimes(int hour, int minute, string expectedError)
    {
        await using var db = database.CreateContext();
        var (vet, service, pet, _) = await ArrangeAsync(db);
        var user = await TestData.UserAsync(db, $"u.{Guid.NewGuid():N}@test");

        var result = await new AppointmentService(db).BookAsync(new BookingRequest(pet.Id, service.Id, vet.Id, At(hour, minute), null), user.Id);

        Assert.False(result.Success);
        Assert.Contains(expectedError, result.Error);
    }

    [Fact]
    public async Task Book_RejectsPastTime_AndServiceNotOffered()
    {
        await using var db = database.CreateContext();
        var (vet, service, pet, _) = await ArrangeAsync(db);
        var otherService = await TestData.ServiceAsync(db, "Başka-" + Guid.NewGuid().ToString("N")[..8]);
        var user = await TestData.UserAsync(db, $"u.{Guid.NewGuid():N}@test");
        var appointmentService = new AppointmentService(db);

        var past = await appointmentService.BookAsync(new BookingRequest(pet.Id, service.Id, vet.Id, DateTime.Today.AddDays(-7).AddHours(10), null), user.Id);
        var tooFar = await appointmentService.BookAsync(new BookingRequest(pet.Id, service.Id, vet.Id,
            DateTime.Today.AddDays(AppointmentService.MaxDaysAhead + 7).AddHours(10), null), user.Id);
        var notOffered = await appointmentService.BookAsync(new BookingRequest(pet.Id, otherService.Id, vet.Id, At(9), null), user.Id);

        Assert.False(past.Success);
        Assert.Equal(AppointmentService.PastTimeMessage, past.Error); // a past day is not reported as "too far ahead"
        Assert.False(tooFar.Success);
        Assert.Contains($"en fazla {AppointmentService.MaxDaysAhead} gün", tooFar.Error);
        Assert.False(notOffered.Success);
        Assert.Contains("bu hizmeti vermiyor", notOffered.Error);
    }

    [Fact]
    public async Task Book_RejectsPartialOverlap_ForVetAndForPet()
    {
        await using var db = database.CreateContext();
        var (vet, service, pet, _) = await ArrangeAsync(db, minutes: 60);
        var (vet2, service2, _, _) = await ArrangeAsync(db, minutes: 60);
        db.VeterinarianClinicServices.Add(new VeterinarianClinicService { VeterinarianId = vet2.Id, ServiceId = service.Id });
        await db.SaveChangesAsync();
        var user = await TestData.UserAsync(db, $"u.{Guid.NewGuid():N}@test");
        var appointmentService = new AppointmentService(db);
        var otherPet = await TestData.PetAsync(db, await TestData.OwnerAsync(db, "Mehmet"), "Karabaş");

        Assert.True((await appointmentService.BookAsync(new BookingRequest(pet.Id, service.Id, vet.Id, At(9), null), user.Id)).Success);

        // Same vet, different pet, starting in the middle of the first appointment (09:30-10:30 vs 09:00-10:00).
        var vetOverlap = await appointmentService.BookAsync(new BookingRequest(otherPet.Id, service.Id, vet.Id, At(9, 30), null), user.Id);
        Assert.Contains("hekimin başka bir randevusu", vetOverlap.Error);

        // Same pet, another vet, overlapping time.
        var petOverlap = await appointmentService.BookAsync(new BookingRequest(pet.Id, service.Id, vet2.Id, At(9, 45), null), user.Id);
        Assert.Contains("Evcil hayvanınızın", petOverlap.Error);

        // Back-to-back is fine: 10:00 starts exactly when 09:00-10:00 ends.
        Assert.True((await appointmentService.BookAsync(new BookingRequest(otherPet.Id, service.Id, vet.Id, At(10), null), user.Id)).Success);
    }

    [Fact]
    public async Task Book_RejectedOrCancelledAppointments_FreeTheSlot()
    {
        await using var db = database.CreateContext();
        var (vet, service, pet, _) = await ArrangeAsync(db);
        var otherPet = await TestData.PetAsync(db, await TestData.OwnerAsync(db, "Mehmet"), "Karabaş");
        await TestData.AppointmentAsync(db, otherPet, vet, service, At(9), AppointmentStatus.Rejected);
        await TestData.AppointmentAsync(db, otherPet, vet, service, At(9, 30), AppointmentStatus.Cancelled);
        var user = await TestData.UserAsync(db, $"u.{Guid.NewGuid():N}@test");

        var result = await new AppointmentService(db).BookAsync(new BookingRequest(pet.Id, service.Id, vet.Id, At(9), null), user.Id);

        Assert.True(result.Success, result.Error);
    }

    /// <summary>
    /// Many requests at the same moment for the same vet, all with DIFFERENT start times whose
    /// intervals overlap (09:00, 09:15, 09:30, 09:45 with a 60-minute service). Exactly one may win;
    /// the database must never contain two overlapping blocking appointments.
    /// </summary>
    [Fact]
    public async Task ConcurrentOverlappingBookings_OnlyOneSucceeds()
    {
        int vetId, serviceId;
        var petIds = new List<int>();
        string userId;
        await using (var db = database.CreateContext())
        {
            var (vet, service, pet, owner) = await ArrangeAsync(db, minutes: 60);
            vetId = vet.Id;
            serviceId = service.Id;
            petIds.Add(pet.Id);
            for (var i = 1; i < 8; i++)
                petIds.Add((await TestData.PetAsync(db, owner, $"Pet{i}")).Id);
            userId = (await TestData.UserAsync(db, $"u.{Guid.NewGuid():N}@test")).Id;
        }

        var starts = new[] { At(9), At(9, 15), At(9, 30), At(9, 45), At(9), At(9, 15), At(9, 30), At(9, 45) };
        using var gate = new SemaphoreSlim(0);
        var tasks = petIds.Select((petId, i) => Task.Run(async () =>
        {
            await using var db = database.CreateContext(); // own connection, like separate web requests
            await gate.WaitAsync();
            return await new AppointmentService(db).BookAsync(new BookingRequest(petId, serviceId, vetId, starts[i], null), userId);
        })).ToList();
        gate.Release(tasks.Count);
        var results = await Task.WhenAll(tasks);

        Assert.Equal(1, results.Count(r => r.Success));

        await using var check = database.CreateContext();
        var saved = await check.Appointments.Where(a => a.VeterinarianId == vetId).ToListAsync();
        Assert.Single(saved);
    }

    /// <summary>Same as above but for one pet booked with two different vets at overlapping times.</summary>
    [Fact]
    public async Task ConcurrentBookingsForSamePet_WithDifferentVets_OnlyOneSucceeds()
    {
        int petId, serviceId;
        var vetIds = new List<int>();
        string userId;
        await using (var db = database.CreateContext())
        {
            var (vet, service, pet, _) = await ArrangeAsync(db, minutes: 60);
            petId = pet.Id;
            serviceId = service.Id;
            vetIds.Add(vet.Id);
            for (var i = 0; i < 3; i++)
            {
                var (otherVet, _, _, _) = await ArrangeAsync(db);
                db.VeterinarianClinicServices.Add(new VeterinarianClinicService { VeterinarianId = otherVet.Id, ServiceId = service.Id });
                vetIds.Add(otherVet.Id);
            }
            await db.SaveChangesAsync();
            userId = (await TestData.UserAsync(db, $"u.{Guid.NewGuid():N}@test")).Id;
        }

        using var gate = new SemaphoreSlim(0);
        var tasks = vetIds.Select((vetId, i) => Task.Run(async () =>
        {
            await using var db = database.CreateContext();
            await gate.WaitAsync();
            return await new AppointmentService(db).BookAsync(new BookingRequest(petId, serviceId, vetId, At(10, 15 * i), null), userId);
        })).ToList();
        gate.Release(tasks.Count);
        var results = await Task.WhenAll(tasks);

        Assert.Equal(1, results.Count(r => r.Success));
    }

    [Fact]
    public async Task StatusChanges_FollowRoles()
    {
        await using var db = database.CreateContext();
        var (vet, service, pet, owner) = await ArrangeAsync(db);
        var otherVet = await TestData.VeterinarianAsync(db, "Zeynep");
        var appointment = await TestData.AppointmentAsync(db, pet, vet, service, At(9));
        var appointmentService = new AppointmentService(db);

        var ownVet = new CurrentUser(vet.UserId, false, null, vet.Id);
        var wrongVet = new CurrentUser(otherVet.UserId, false, null, otherVet.Id);
        var memberUser = await TestData.UserAsync(db, $"m.{Guid.NewGuid():N}@test");
        var member = new CurrentUser(memberUser.Id, false, owner.Id, null);

        Assert.NotNull(await appointmentService.ChangeStatusAsync(wrongVet, appointment.Id, AppointmentStatus.Approved, null));
        Assert.NotNull(await appointmentService.ChangeStatusAsync(member, appointment.Id, AppointmentStatus.Approved, null));
        Assert.Equal("Reddetme nedeni yazılmalıdır.", await appointmentService.ChangeStatusAsync(ownVet, appointment.Id, AppointmentStatus.Rejected, " "));
        Assert.Null(await appointmentService.ChangeStatusAsync(ownVet, appointment.Id, AppointmentStatus.Approved, null));
        // Completing is only possible after the visit has started.
        Assert.NotNull(await appointmentService.ChangeStatusAsync(ownVet, appointment.Id, AppointmentStatus.Completed, null));
        Assert.Null(await appointmentService.ChangeStatusAsync(member, appointment.Id, AppointmentStatus.Cancelled, "Gelemiyorum"));

        var saved = await db.Appointments.AsNoTracking().SingleAsync(a => a.Id == appointment.Id);
        Assert.Equal(AppointmentStatus.Cancelled, saved.Status);
        Assert.Equal("Gelemiyorum", saved.StatusReason);
        Assert.Equal(memberUser.Id, saved.StatusChangedByUserId);
    }
}
