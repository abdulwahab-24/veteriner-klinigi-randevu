using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Tests.Integration;

/// <summary>
/// Authorization sweep over real HTTP for the write (POST) side of every area and the pages added on
/// 11-14 December (appointment status workflow, search, "Çalışma Saatlerim"). Complements
/// RoleAccessTests (mostly GET pages) and CrossUserIsolationTests (member IDOR): each refused request is
/// checked in the database too, so "refused" always means "nothing changed", and each rule has an
/// allowed counterpart that succeeds, so the refusal comes from the rule and not from a broken form.
/// </summary>
[Collection(AuthorizationCollection.Name)]
public class AuthorizationSweepTests(AuthorizationTestHost host)
{
    // ----- Unauthenticated -----

    [Fact]
    public async Task SignedOut_EveryWriteAction_RedirectsToLogin_AndChangesNothing()
    {
        using var client = host.CreateClient();
        var petCount = await host.QueryAsync(db => db.Pets.CountAsync());
        var vaccinationCount = await host.QueryAsync(db => db.Vaccinations.CountAsync());

        string[] urls =
        [
            "/Pets/Create", $"/Pets/Edit/{host.PetA.Id}", $"/Pets/Delete/{host.PetA.Id}",
            "/Appointments/Create", $"/Appointments/Edit/{host.UpcomingA.Id}", $"/Appointments/Delete/{host.UpcomingA.Id}",
            $"/Appointments/Approve/{host.UpcomingA.Id}", $"/Appointments/Reject/{host.UpcomingA.Id}",
            $"/Appointments/Complete/{host.UpcomingA.Id}", $"/Appointments/NoShow/{host.UpcomingA.Id}",
            "/Examinations/Create", $"/Examinations/Edit/{host.ExaminationA.Id}", $"/Examinations/Delete/{host.ExaminationA.Id}",
            "/Vaccinations/Create", $"/Vaccinations/Edit/{host.VaccinationA.Id}", $"/Vaccinations/Delete/{host.VaccinationA.Id}",
            "/AccessTokens/Create", "/AccessTokens/Revoke/1", "/Profile",
            "/Owners/Create", $"/Owners/Edit/{host.OwnerA.Id}", $"/Owners/Delete/{host.OwnerA.Id}",
            "/Services/Create", "/Specialties/Create", "/WorkingHours",
            "/Veterinarians/Create", $"/Veterinarians/AddAvailability/{host.VetA.VeterinarianId}",
            $"/Veterinarians/AddTimeOff/{host.VetA.VeterinarianId}"
        ];
        foreach (var url in urls)
        {
            var response = await client.PostAsync(url, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Name"] = "Anonim", ["Diagnosis"] = "Anonim", ["Reason"] = "Anonim"
            }));
            HttpAssert.RedirectsToLogin(response);
        }

        Assert.Equal(petCount, await host.QueryAsync(db => db.Pets.CountAsync()));
        Assert.Equal(vaccinationCount, await host.QueryAsync(db => db.Vaccinations.CountAsync()));
        Assert.Equal(AppointmentStatus.Pending, await host.StatusOfAsync(host.UpcomingA.Id));
        Assert.Equal("Pamuk", await host.QueryAsync(db => db.Pets.Where(p => p.Id == host.PetA.Id).Select(p => p.Name).SingleAsync()));
        Assert.Equal("Tani-A-Gizli", await host.QueryAsync(db =>
            db.ExaminationRecords.Where(e => e.Id == host.ExaminationA.Id).Select(e => e.Diagnosis).SingleAsync()));
    }

    [Fact]
    public async Task SignedOut_PhotoRescheduleAndSearchPages_RedirectToLogin()
    {
        using var client = host.CreateClient();

        HttpAssert.RedirectsToLogin(await client.GetAsync($"/Pets/Photo/{host.PetB.Id}"));
        HttpAssert.RedirectsToLogin(await client.GetAsync($"/Appointments/Edit/{host.UpcomingB.Id}?date={DateTime.Today.AddDays(9):yyyy-MM-dd}"));
        HttpAssert.RedirectsToLogin(await client.GetAsync("/Appointments?period=all&search=Karab"));
    }

    // ----- Veterinarian: another veterinarian's appointments -----

    [Fact]
    public async Task Veterinarian_CannotRejectOrCancelAnotherVeterinariansAppointment()
    {
        // Hours of new appointments are unique per veterinarian in this shared database (unique index on vet + start).
        var other = await host.NewAppointmentAsync(host.PetB, host.VetB, 17);
        using var vet = await host.SignInAsync(host.VetA);

        foreach (var action in new[] { "Reject", "Cancel" })
            HttpAssert.NotFound(await AuthorizationTestHost.PostFormAsync(vet, $"/Appointments/{action}/{other.Id}",
                new() { ["Reason"] = "Baska hekimin randevusu" }));

        Assert.Equal(AppointmentStatus.Pending, await host.StatusOfAsync(other.Id));
        Assert.Null(await host.QueryAsync(db => db.Appointments.Where(a => a.Id == other.Id).Select(a => a.StatusReason).SingleAsync()));
    }

    [Fact]
    public async Task Veterinarian_CannotCompleteOrMarkNoShow_AnotherVeterinariansAppointment_ButTheOwnVeterinarianCan()
    {
        var forComplete = await PastApprovedAppointmentAsync(host.PetB, host.VetB, 9);
        var forNoShow = await PastApprovedAppointmentAsync(host.PetB, host.VetB, 13);
        using var vetA = await host.SignInAsync(host.VetA);
        using var vetB = await host.SignInAsync(host.VetB);

        HttpAssert.NotFound(await AuthorizationTestHost.PostFormAsync(vetA, $"/Appointments/Complete/{forComplete.Id}"));
        HttpAssert.NotFound(await AuthorizationTestHost.PostFormAsync(vetA, $"/Appointments/NoShow/{forNoShow.Id}"));
        Assert.Equal(AppointmentStatus.Approved, await host.StatusOfAsync(forComplete.Id));
        Assert.Equal(AppointmentStatus.Approved, await host.StatusOfAsync(forNoShow.Id));

        HttpAssert.RedirectsTo(await AuthorizationTestHost.PostFormAsync(vetB, $"/Appointments/Complete/{forComplete.Id}"),
            $"/Appointments/Details/{forComplete.Id}");
        HttpAssert.RedirectsTo(await AuthorizationTestHost.PostFormAsync(vetB, $"/Appointments/NoShow/{forNoShow.Id}"),
            $"/Appointments/Details/{forNoShow.Id}");
        Assert.Equal(AppointmentStatus.Completed, await host.StatusOfAsync(forComplete.Id));
        Assert.Equal(AppointmentStatus.NoShow, await host.StatusOfAsync(forNoShow.Id));
    }

    [Fact]
    public async Task Veterinarian_RejectsOwnPendingAppointment()
    {
        var own = await host.NewAppointmentAsync(host.PetA, host.VetA, 15);
        using var vet = await host.SignInAsync(host.VetA);

        var response = await AuthorizationTestHost.PostFormAsync(vet, $"/Appointments/Reject/{own.Id}", new() { ["Reason"] = "Hekim izinli" });

        HttpAssert.RedirectsTo(response, $"/Appointments/Details/{own.Id}");
        Assert.Equal(AppointmentStatus.Rejected, await host.StatusOfAsync(own.Id));
    }

    [Fact]
    public async Task Veterinarian_OpensOwnRescheduleForm_ButNotAnotherVeterinarians()
    {
        using var vet = await host.SignInAsync(host.VetA);

        await HttpAssert.OkAsync(await vet.GetAsync($"/Appointments/Edit/{host.UpcomingA.Id}"));
        var other = await vet.GetAsync($"/Appointments/Edit/{host.UpcomingB.Id}?veterinarianId={host.VetB.VeterinarianId}");
        HttpAssert.NotFound(other);
        Assert.DoesNotContain("Karabas", await other.Content.ReadAsStringAsync());
    }

    // ----- Role-only write actions (posted directly, without the hidden buttons) -----

    [Fact]
    public async Task Veterinarian_PostingBookingPetOrAdminForms_IsDenied_AndNothingIsCreated()
    {
        var appointment = await host.NewAppointmentAsync(host.PetA, host.VetA, 16);
        using var vet = await host.SignInAsync(host.VetA);
        var name = "HekimEkledi" + Guid.NewGuid().ToString("N")[..6];

        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(vet, "/Pets/Create", new()
        {
            ["Name"] = name, ["Species"] = "Cat", ["BirthDate"] = "2023-01-01", ["WeightKg"] = "3", ["IsActive"] = "true"
        }));
        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(vet, "/Appointments/Create", new()
        {
            ["PetId"] = host.PetA.Id.ToString(), ["ServiceId"] = host.Service.Id.ToString(),
            ["Date"] = DateTime.Today.AddDays(9).ToString("yyyy-MM-dd"),
            ["Slot"] = $"{host.VetA.VeterinarianId}|{DateTime.Today.AddDays(9):yyyy-MM-dd}T10:00"
        }));
        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(vet, $"/Appointments/Delete/{appointment.Id}"));
        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(vet, $"/Examinations/Delete/{host.ExaminationA.Id}"));
        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(vet, "/Owners/Create", new()
        {
            ["FirstName"] = name, ["LastName"] = "Test", ["Phone"] = "05551112233"
        }));

        Assert.False(await host.QueryAsync(db => db.Pets.AnyAsync(p => p.Name == name)));
        Assert.False(await host.QueryAsync(db => db.Owners.AnyAsync(o => o.FirstName == name)));
        Assert.True(await host.QueryAsync(db => db.Appointments.AnyAsync(a => a.Id == appointment.Id)));
        Assert.True(await host.QueryAsync(db => db.ExaminationRecords.AnyAsync(e => e.Id == host.ExaminationA.Id)));
        Assert.False(await host.QueryAsync(db => db.Appointments.AnyAsync(a => a.PetId == host.PetA.Id
                                                                             && a.StartDateTime >= DateTime.Today.AddDays(9))));
    }

    [Fact]
    public async Task PersonalSchedule_RejectsOtherVetAndOverlappingLeave()
    {
        using var client = await host.SignInAsync(host.VetA);
        var id = host.VetA.VeterinarianId!.Value;
        var other = host.VetB.VeterinarianId!.Value;
        var day = DateTime.Today.AddDays(155);
        Dictionary<string, string> form = new()
        {
            ["NewTimeOff.StartDateTime"] = day.ToString("yyyy-MM-ddT09:00"),
            ["NewTimeOff.EndDateTime"] = day.ToString("yyyy-MM-ddT10:00"),
            ["NewTimeOff.Reason"] = "Schedule test"
        };
        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(client, $"/MySchedule/AddTimeOff/{other}", form));
        for (var i = 0; i < 2; i++)
            HttpAssert.RedirectsTo(await AuthorizationTestHost.PostFormAsync(client, $"/MySchedule/AddTimeOff/{id}", form), "/MySchedule");

        var row = await host.QueryAsync(db => db.VeterinarianTimeOffs.SingleAsync(t => t.Reason == "Schedule test"));
        Assert.Equal(id, row.VeterinarianId);
        HttpAssert.RedirectsTo(await AuthorizationTestHost.PostFormAsync(client,
            $"/MySchedule/DeleteTimeOff/{id}?timeOffId={row.Id}"), "/MySchedule");
        Assert.False(await host.QueryAsync(db => db.VeterinarianTimeOffs.AnyAsync(t => t.Id == row.Id)));
    }

    [Fact]
    public async Task Veterinarian_CannotUseAdminScheduleRoutes()
    {
        using var vet = await host.SignInAsync(host.VetA);
        var vetId = host.VetA.VeterinarianId!.Value;
        var availabilities = await host.QueryAsync(db => db.VeterinarianAvailabilities.CountAsync(a => a.VeterinarianId == vetId));
        var timeOffs = await host.QueryAsync(db => db.VeterinarianTimeOffs.CountAsync(t => t.VeterinarianId == vetId));
        var clinicHours = await host.QueryAsync(db => db.ClinicWorkingHours.AsNoTracking()
            .OrderBy(h => h.DayOfWeek).Select(h => new { h.DayOfWeek, h.OpenTime, h.CloseTime, h.IsClosed }).ToListAsync());

        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(vet, $"/Veterinarians/AddAvailability/{vetId}", new()
        {
            ["NewAvailability.DayOfWeek"] = "Saturday", ["NewAvailability.StartTime"] = "10:00", ["NewAvailability.EndTime"] = "12:00"
        }));
        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(vet, $"/Veterinarians/AddTimeOff/{vetId}", new()
        {
            ["NewTimeOff.StartDateTime"] = DateTime.Today.AddDays(20).ToString("yyyy-MM-ddT09:00"),
            ["NewTimeOff.EndDateTime"] = DateTime.Today.AddDays(21).ToString("yyyy-MM-ddT09:00"),
            ["NewTimeOff.Reason"] = "Kendi kendine izin"
        }));
        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(vet, "/WorkingHours", new()
        {
            ["hours[0].DayOfWeek"] = "Sunday", ["hours[0].OpenTime"] = "08:00", ["hours[0].CloseTime"] = "20:00", ["hours[0].IsClosed"] = "false"
        }));
        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(vet, $"/Veterinarians/Edit/{vetId}", new()
        {
            ["FirstName"] = "Degisti", ["LastName"] = "Hekim"
        }));

        Assert.Equal(availabilities, await host.QueryAsync(db => db.VeterinarianAvailabilities.CountAsync(a => a.VeterinarianId == vetId)));
        Assert.Equal(timeOffs, await host.QueryAsync(db => db.VeterinarianTimeOffs.CountAsync(t => t.VeterinarianId == vetId)));
        Assert.Equal("Ali", await host.QueryAsync(db => db.Veterinarians.Where(v => v.Id == vetId).Select(v => v.FirstName).SingleAsync()));
        Assert.Equal(clinicHours, await host.QueryAsync(db => db.ClinicWorkingHours.AsNoTracking()
            .OrderBy(h => h.DayOfWeek).Select(h => new { h.DayOfWeek, h.OpenTime, h.CloseTime, h.IsClosed }).ToListAsync()));
    }

    [Fact]
    public async Task Member_PostingMedicalRecordForms_IsDenied_EvenForOwnPet()
    {
        using var member = await host.SignInAsync(host.MemberA);
        var name = "UyeAsisi" + Guid.NewGuid().ToString("N")[..6];

        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(member, "/Vaccinations/Create", new()
        {
            ["PetId"] = host.PetA.Id.ToString(), ["VaccineName"] = name, ["AdministeredDate"] = DateTime.Today.ToString("yyyy-MM-dd")
        }));
        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(member, $"/Vaccinations/Edit/{host.VaccinationA.Id}", new()
        {
            ["PetId"] = host.PetA.Id.ToString(), ["VaccineName"] = name, ["AdministeredDate"] = DateTime.Today.ToString("yyyy-MM-dd")
        }));
        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(member, $"/Vaccinations/Delete/{host.VaccinationA.Id}"));
        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(member, $"/Examinations/Edit/{host.ExaminationA.Id}",
            new() { ["Diagnosis"] = "Uye degistirdi" }));
        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(member, $"/Examinations/Delete/{host.ExaminationA.Id}"));
        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(member, "/Examinations/Create", new()
        {
            ["AppointmentId"] = host.UpcomingA.Id.ToString(), ["Diagnosis"] = "Uye yazdi"
        }));

        Assert.False(await host.QueryAsync(db => db.Vaccinations.AnyAsync(v => v.VaccineName == name)));
        Assert.Equal("Asi-A-Kuduz", await host.QueryAsync(db =>
            db.Vaccinations.Where(v => v.Id == host.VaccinationA.Id).Select(v => v.VaccineName).SingleAsync()));
        Assert.Equal("Tani-A-Gizli", await host.QueryAsync(db =>
            db.ExaminationRecords.Where(e => e.Id == host.ExaminationA.Id).Select(e => e.Diagnosis).SingleAsync()));
        Assert.False(await host.QueryAsync(db => db.ExaminationRecords.AnyAsync(e => e.Diagnosis == "Uye yazdi")));
    }

    [Fact]
    public async Task Member_PostingAdminForms_IsDenied_AndAnotherMembersOwnerRecordStays()
    {
        using var member = await host.SignInAsync(host.MemberA);
        var name = "UyeHizmeti" + Guid.NewGuid().ToString("N")[..6];

        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(member, $"/Owners/Edit/{host.OwnerB.Id}", new()
        {
            ["FirstName"] = "Ele", ["LastName"] = "Gecirildi", ["Phone"] = "05559998877", ["IsActive"] = "true"
        }));
        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(member, $"/Owners/Delete/{host.OwnerB.Id}"));
        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(member, "/Services/Create", new()
        {
            ["Name"] = name, ["DurationMinutes"] = "30", ["Price"] = "1"
        }));
        HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(member, $"/Appointments/Delete/{host.UpcomingB.Id}"));

        var ownerB = await host.QueryAsync(db => db.Owners.AsNoTracking().SingleAsync(o => o.Id == host.OwnerB.Id));
        Assert.Equal("Mehmet", ownerB.FirstName);
        Assert.Equal("05550000000", ownerB.Phone);
        Assert.False(await host.QueryAsync(db => db.ClinicServices.AnyAsync(s => s.Name == name)));
        Assert.True(await host.QueryAsync(db => db.Appointments.AnyAsync(a => a.Id == host.UpcomingB.Id)));
    }

    // ----- "Çalışma Saatlerim" (14 December): the veterinarian comes from the login only -----

    [Fact]
    public async Task MySchedule_IgnoresAVeterinarianIdInTheAddress()
    {
        var reason = "Izin-B-" + Guid.NewGuid().ToString("N")[..8];
        await host.QueryAsync(async db =>
        {
            db.VeterinarianTimeOffs.Add(new VeterinarianTimeOff
            {
                VeterinarianId = host.VetB.VeterinarianId!.Value,
                StartDateTime = DateTime.Today.AddDays(70).AddHours(9),
                EndDateTime = DateTime.Today.AddDays(70).AddHours(12),
                Reason = reason
            });
            return await db.SaveChangesAsync();
        });
        using var vetA = await host.SignInAsync(host.VetA);
        using var vetB = await host.SignInAsync(host.VetB);

        Assert.Contains(reason, await HttpAssert.OkAsync(await vetB.GetAsync("/MySchedule")));
        foreach (var url in new[]
                 {
                     $"/MySchedule?id={host.VetB.VeterinarianId}", $"/MySchedule?veterinarianId={host.VetB.VeterinarianId}",
                     $"/MySchedule/Index/{host.VetB.VeterinarianId}"
                 })
            Assert.DoesNotContain(reason, await HttpAssert.OkAsync(await vetA.GetAsync(url)));
    }

    // ----- Appointment search (13 December) -----

    [Fact]
    public async Task Search_ByAnotherOwnersOrVeterinariansName_FindsNothingOutsideOwnRecords()
    {
        using var member = await host.SignInAsync(host.MemberA);
        using var vet = await host.SignInAsync(host.VetA);

        foreach (var search in new[] { "Mehmet", "Zeynep", "Kara" })
        {
            Assert.DoesNotContain("Karabas", await HttpAssert.OkAsync(await member.GetAsync($"/Appointments?period=all&search={search}")));
            Assert.DoesNotContain("Karabas", await HttpAssert.OkAsync(await vet.GetAsync($"/Appointments?period=all&search={search}")));
        }

        // The search itself works: the own record is found by the owner's and the veterinarian's name.
        Assert.Contains("Pamuk", await HttpAssert.OkAsync(await member.GetAsync("/Appointments?period=all&search=Ali")));
        Assert.Contains("Pamuk", await HttpAssert.OkAsync(await vet.GetAsync("/Appointments?period=all&search=Ayse")));
    }

    [Fact]
    public async Task Admin_SearchFindsEveryMembersAppointments()
    {
        using var admin = await host.SignInAsync(host.Admin);

        Assert.Contains("Karabas", await HttpAssert.OkAsync(await admin.GetAsync("/Appointments?period=all&search=Mehmet")));
        Assert.Contains("Pamuk", await HttpAssert.OkAsync(await admin.GetAsync("/Appointments?period=all&search=Ayse")));
    }

    // ----- Admin success paths -----

    [Fact]
    public async Task Admin_OpensAnyRescheduleForm_AndDeletesAnAppointment()
    {
        var appointment = await host.NewAppointmentAsync(host.PetB, host.VetB, 16);
        using var admin = await host.SignInAsync(host.Admin);

        await HttpAssert.OkAsync(await admin.GetAsync($"/Appointments/Edit/{host.UpcomingA.Id}"));
        await HttpAssert.OkAsync(await admin.GetAsync($"/Appointments/Edit/{host.UpcomingB.Id}"));

        var delete = await AuthorizationTestHost.PostFormAsync(admin, $"/Appointments/Delete/{appointment.Id}");

        HttpAssert.RedirectsTo(delete, "/Appointments");
        Assert.False(await host.QueryAsync(db => db.Appointments.AnyAsync(a => a.Id == appointment.Id)));
    }

    [Fact]
    public async Task Admin_DeletingAMissingRecord_Gets404()
    {
        using var admin = await host.SignInAsync(host.Admin);

        HttpAssert.NotFound(await admin.GetAsync("/Appointments/Delete/999999"));
        HttpAssert.NotFound(await AuthorizationTestHost.PostFormAsync(admin, "/Appointments/Delete/999999"));
        HttpAssert.NotFound(await admin.GetAsync("/Pets/Details/999999"));
    }

    /// <summary>A past appointment that is Approved, the only state that can be completed or marked as no-show.</summary>
    private async Task<Appointment> PastApprovedAppointmentAsync(Pet pet, TestUser vet, int hour)
    {
        await using var db = host.Database.CreateContext();
        var veterinarian = await db.Veterinarians.SingleAsync(v => v.Id == vet.VeterinarianId);
        return await TestData.AppointmentAsync(db, pet, veterinarian, host.Service,
            DateTime.Today.AddDays(-2).AddHours(hour), AppointmentStatus.Approved);
    }
}
