using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Tests.Integration;

/// <summary>
/// The assignment's IDOR rule over real HTTP: "a member must not see another member's pet or
/// appointment by changing the id in the address bar". Another user's record answers 404 (the same
/// as a record that does not exist), lists never contain it, and posted ids of others change nothing.
/// The same holds for veterinarians and the pets/records of another veterinarian's patients.
/// </summary>
[Collection(AuthorizationCollection.Name)]
public class CrossUserIsolationTests(AuthorizationTestHost host)
{
    [Fact]
    public async Task Member_OpensOwnRecords()
    {
        using var member = await host.SignInAsync(host.MemberA);

        foreach (var url in new[]
                 {
                     $"/Pets/Details/{host.PetA.Id}", $"/Pets/Edit/{host.PetA.Id}",
                     $"/Appointments/Details/{host.UpcomingA.Id}", $"/Appointments/Edit/{host.UpcomingA.Id}",
                     $"/Examinations/Details/{host.ExaminationA.Id}"
                 })
            await HttpAssert.OkAsync(await member.GetAsync(url));
    }

    [Fact]
    public async Task Member_ChangingTheIdToAnotherMembersRecord_Gets404()
    {
        using var member = await host.SignInAsync(host.MemberA);

        foreach (var url in new[]
                 {
                     $"/Pets/Details/{host.PetB.Id}", $"/Pets/Edit/{host.PetB.Id}", $"/Pets/Delete/{host.PetB.Id}",
                     $"/Pets/Photo/{host.PetB.Id}",
                     $"/Appointments/Details/{host.UpcomingB.Id}", $"/Appointments/Edit/{host.UpcomingB.Id}",
                     $"/Appointments/Create?PetId={host.PetB.Id}&ServiceId={host.Service.Id}",
                     $"/Examinations/Details/{host.ExaminationB.Id}"
                 })
        {
            var response = await member.GetAsync(url);
            HttpAssert.NotFound(response);
            Assert.DoesNotContain("Karabas", await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task Member_Lists_ContainOnlyOwnPetsAndRecords()
    {
        using var member = await host.SignInAsync(host.MemberA);

        var pets = await HttpAssert.OkAsync(await member.GetAsync("/Pets"));
        var appointments = await HttpAssert.OkAsync(await member.GetAsync("/Appointments?period=all"));
        var examinations = await HttpAssert.OkAsync(await member.GetAsync("/Examinations"));
        var vaccinations = await HttpAssert.OkAsync(await member.GetAsync("/Vaccinations"));

        Assert.Contains("Pamuk", pets);
        Assert.Contains("Pamuk", appointments);
        Assert.Contains("Tani-A-Gizli", examinations);
        Assert.Contains("Asi-A-Kuduz", vaccinations);
        foreach (var page in new[] { pets, appointments, examinations, vaccinations })
        {
            Assert.DoesNotContain("Karabas", page);
            Assert.DoesNotContain("Tani-B-Gizli", page);
            Assert.DoesNotContain("Asi-B-Karma", page);
        }
    }

    [Fact]
    public async Task Member_SearchingForAnotherMembersPet_FindsNothing()
    {
        using var member = await host.SignInAsync(host.MemberA);

        // The search box shows the typed text again, so search for a part and look for the full name.
        foreach (var url in new[] { "/Pets?search=Karab", "/Appointments?period=all&search=Karab",
                                    "/Examinations?search=Karab", "/Vaccinations?search=Karab" })
            Assert.DoesNotContain("Karabas", await HttpAssert.OkAsync(await member.GetAsync(url)));
    }

    [Fact]
    public async Task Member_CancellingAnotherMembersAppointment_Gets404_AndStatusStays()
    {
        var appointment = await host.NewAppointmentAsync(host.PetB, host.VetB, 12);
        using var member = await host.SignInAsync(host.MemberA);

        foreach (var action in new[] { "Cancel", "Approve", "Reject", "Complete", "NoShow" })
            HttpAssert.NotFound(await AuthorizationTestHost.PostFormAsync(member, $"/Appointments/{action}/{appointment.Id}",
                new() { ["Reason"] = "deneme" }));

        Assert.Equal(AppointmentStatus.Pending, await host.StatusOfAsync(appointment.Id));
    }

    [Fact]
    public async Task Member_CanCancelOwnAppointment_ButCannotApproveIt()
    {
        var appointment = await host.NewAppointmentAsync(host.PetA, host.VetA, 13);
        using var member = await host.SignInAsync(host.MemberA);

        await AuthorizationTestHost.PostFormAsync(member, $"/Appointments/Approve/{appointment.Id}");
        Assert.Equal(AppointmentStatus.Pending, await host.StatusOfAsync(appointment.Id));

        var cancel = await AuthorizationTestHost.PostFormAsync(member, $"/Appointments/Cancel/{appointment.Id}");
        HttpAssert.RedirectsTo(cancel, $"/Appointments/Details/{appointment.Id}");
        Assert.Equal(AppointmentStatus.Cancelled, await host.StatusOfAsync(appointment.Id));
    }

    [Fact]
    public async Task Member_PostingAnotherMembersPetId_ChangesNothing()
    {
        using var member = await host.SignInAsync(host.MemberA);

        // Booking for someone else's pet.
        var book = await AuthorizationTestHost.PostFormAsync(member, "/Appointments/Create", new()
        {
            ["PetId"] = host.PetB.Id.ToString(),
            ["ServiceId"] = host.Service.Id.ToString(),
            ["Date"] = DateTime.Today.AddDays(7).ToString("yyyy-MM-dd"),
            ["Slot"] = $"{host.VetB.VeterinarianId}|{DateTime.Today.AddDays(7):yyyy-MM-dd}T10:00"
        });
        HttpAssert.NotFound(book);

        // Editing and deleting someone else's pet.
        var edit = await AuthorizationTestHost.PostFormAsync(member, $"/Pets/Edit/{host.PetB.Id}", new()
        {
            ["Name"] = "Ele gecirildi", ["Species"] = "Dog", ["BirthDate"] = "2022-01-01", ["WeightKg"] = "4", ["IsActive"] = "true"
        });
        HttpAssert.NotFound(edit);
        HttpAssert.NotFound(await AuthorizationTestHost.PostFormAsync(member, $"/Pets/Delete/{host.PetB.Id}"));

        var petB = await host.QueryAsync(db => db.Pets.AsNoTracking().SingleAsync(p => p.Id == host.PetB.Id));
        Assert.Equal("Karabas", petB.Name);
        Assert.Equal(host.OwnerB.Id, petB.OwnerId);
        Assert.False(await host.QueryAsync(db => db.Appointments.AnyAsync(a => a.PetId == host.PetB.Id
                                                                             && a.StartDateTime >= DateTime.Today.AddDays(7))));
    }

    [Fact]
    public async Task Member_NewPet_AlwaysBelongsToTheMember_EvenWithAnotherOwnerIdPosted()
    {
        using var member = await host.SignInAsync(host.MemberA);
        var name = "Yeni" + Guid.NewGuid().ToString("N")[..6];

        var response = await AuthorizationTestHost.PostFormAsync(member, "/Pets/Create", new()
        {
            ["OwnerId"] = host.OwnerB.Id.ToString(),
            ["Name"] = name, ["Species"] = "Cat", ["BirthDate"] = "2023-05-01", ["WeightKg"] = "3.5", ["IsActive"] = "true"
        });

        Assert.Equal(System.Net.HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(host.OwnerA.Id, await host.QueryAsync(db => db.Pets.Where(p => p.Name == name).Select(p => p.OwnerId).SingleAsync()));
    }

    [Fact]
    public async Task Veterinarian_SeesOnlyOwnPatients_AndOwnAppointments()
    {
        using var vet = await host.SignInAsync(host.VetA);

        await HttpAssert.OkAsync(await vet.GetAsync($"/Pets/Details/{host.PetA.Id}"));
        await HttpAssert.OkAsync(await vet.GetAsync($"/Appointments/Details/{host.UpcomingA.Id}"));
        await HttpAssert.OkAsync(await vet.GetAsync($"/Examinations/Details/{host.ExaminationA.Id}"));

        foreach (var url in new[]
                 {
                     $"/Pets/Details/{host.PetB.Id}", $"/Pets/Photo/{host.PetB.Id}",
                     $"/Appointments/Details/{host.UpcomingB.Id}", $"/Appointments/Edit/{host.UpcomingB.Id}",
                     $"/Examinations/Details/{host.ExaminationB.Id}"
                 })
            HttpAssert.NotFound(await vet.GetAsync(url));

        var appointments = await HttpAssert.OkAsync(await vet.GetAsync("/Appointments?period=all"));
        Assert.Contains("Pamuk", appointments);
        Assert.DoesNotContain("Karabas", appointments);
        Assert.DoesNotContain("Karabas", await HttpAssert.OkAsync(await vet.GetAsync("/Pets")));
        Assert.DoesNotContain("Tani-B-Gizli", await HttpAssert.OkAsync(await vet.GetAsync("/Examinations")));
        Assert.DoesNotContain("Asi-B-Karma", await HttpAssert.OkAsync(await vet.GetAsync("/Vaccinations")));
    }

    [Fact]
    public async Task Veterinarian_CannotChangeAnotherVeterinariansMedicalRecords()
    {
        using var vet = await host.SignInAsync(host.VetA);

        foreach (var url in new[]
                 {
                     $"/Examinations/Edit/{host.ExaminationB.Id}", $"/Examinations/Create?appointmentId={host.PastB.Id}",
                     $"/Vaccinations/Edit/{host.VaccinationB.Id}", $"/Vaccinations/Delete/{host.VaccinationB.Id}"
                 })
            HttpAssert.NotFound(await vet.GetAsync(url));

        HttpAssert.NotFound(await AuthorizationTestHost.PostFormAsync(vet, $"/Vaccinations/Delete/{host.VaccinationB.Id}"));
        HttpAssert.NotFound(await AuthorizationTestHost.PostFormAsync(vet, $"/Examinations/Edit/{host.ExaminationB.Id}",
            new() { ["Diagnosis"] = "Degistirildi" }));

        Assert.True(await host.QueryAsync(db => db.Vaccinations.AnyAsync(v => v.Id == host.VaccinationB.Id)));
        Assert.Equal("Tani-B-Gizli", await host.QueryAsync(db =>
            db.ExaminationRecords.Where(e => e.Id == host.ExaminationB.Id).Select(e => e.Diagnosis).SingleAsync()));
    }

    [Fact]
    public async Task Veterinarian_CannotRecordAVaccinationForAnotherVeterinariansPatient()
    {
        using var vet = await host.SignInAsync(host.VetA);
        var name = "Asi-" + Guid.NewGuid().ToString("N")[..6];

        var response = await AuthorizationTestHost.PostFormAsync(vet, "/Vaccinations/Create", new()
        {
            ["PetId"] = host.PetB.Id.ToString(),
            ["VaccineName"] = name,
            ["AdministeredDate"] = DateTime.Today.ToString("yyyy-MM-dd")
        });

        // The form is shown again with "pet not found"; nothing is written.
        await HttpAssert.OkAsync(response);
        Assert.False(await host.QueryAsync(db => db.Vaccinations.AnyAsync(v => v.VaccineName == name)));

        // The same form for the veterinarian's own patient is saved (so the refusal above is the ownership rule).
        var own = await AuthorizationTestHost.PostFormAsync(vet, "/Vaccinations/Create", new()
        {
            ["PetId"] = host.PetA.Id.ToString(),
            ["VaccineName"] = name,
            ["AdministeredDate"] = DateTime.Today.ToString("yyyy-MM-dd")
        });
        HttpAssert.RedirectsTo(own, $"/Pets/Details/{host.PetA.Id}");
        Assert.Equal(host.PetA.Id, await host.QueryAsync(db => db.Vaccinations.Where(v => v.VaccineName == name).Select(v => v.PetId).SingleAsync()));
    }

    [Fact]
    public async Task Veterinarian_ApprovesOwnAppointment_ButNotAnotherVeterinarians()
    {
        var own = await host.NewAppointmentAsync(host.PetA, host.VetA, 14);
        var other = await host.NewAppointmentAsync(host.PetB, host.VetB, 14);
        using var vet = await host.SignInAsync(host.VetA);

        HttpAssert.NotFound(await AuthorizationTestHost.PostFormAsync(vet, $"/Appointments/Approve/{other.Id}"));
        HttpAssert.RedirectsTo(await AuthorizationTestHost.PostFormAsync(vet, $"/Appointments/Approve/{own.Id}"),
            $"/Appointments/Details/{own.Id}");

        Assert.Equal(AppointmentStatus.Pending, await host.StatusOfAsync(other.Id));
        Assert.Equal(AppointmentStatus.Approved, await host.StatusOfAsync(own.Id));
    }

    [Fact]
    public async Task AccessTokens_AnotherUsersTokenCannotBeRevoked()
    {
        await host.CreateTokenAsync(host.MemberB);
        var tokenId = await host.QueryAsync(db => db.McpAccessTokens
            .Where(t => t.UserId == host.MemberB.Id).Select(t => t.Id).FirstAsync());
        using var member = await host.SignInAsync(host.MemberA);

        HttpAssert.NotFound(await AuthorizationTestHost.PostFormAsync(member, $"/AccessTokens/Revoke/{tokenId}"));
        Assert.Null(await host.QueryAsync(db => db.McpAccessTokens.Where(t => t.Id == tokenId).Select(t => t.RevokedAt).SingleAsync()));
    }
}
