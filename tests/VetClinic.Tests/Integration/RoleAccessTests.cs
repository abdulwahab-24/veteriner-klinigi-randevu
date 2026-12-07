using System.Net;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Tests.Integration;

/// <summary>
/// Role rules over real HTTP: signed-out visitors are sent to the login page, signed-in users without
/// the role get the access-denied page, and each role reaches its own pages.
/// </summary>
[Collection(AuthorizationCollection.Name)]
public class RoleAccessTests(AuthorizationTestHost host)
{
    public static TheoryData<string> ProtectedPages() =>
    [
        "/Dashboard", "/Pets", "/Pets/Create", "/Appointments", "/Appointments/Create", "/Examinations",
        "/Vaccinations", "/Vaccinations/Create", "/AccessTokens", "/MySchedule", "/Owners", "/Veterinarians",
        "/Services", "/Specialties", "/WorkingHours", "/Admin/RestApiDemo"
    ];

    [Theory]
    [MemberData(nameof(ProtectedPages))]
    public async Task SignedOut_ProtectedPage_RedirectsToLogin(string url)
    {
        using var client = host.CreateClient();

        HttpAssert.RedirectsToLogin(await client.GetAsync(url));
    }

    [Fact]
    public async Task SignedOut_RecordPages_RedirectToLogin_WithoutShowingData()
    {
        using var client = host.CreateClient();

        foreach (var url in new[]
                 {
                     $"/Pets/Details/{host.PetA.Id}", $"/Pets/Photo/{host.PetA.Id}", $"/Pets/Edit/{host.PetA.Id}",
                     $"/Appointments/Details/{host.UpcomingA.Id}", $"/Appointments/Edit/{host.UpcomingA.Id}",
                     $"/Appointments/Delete/{host.UpcomingA.Id}", $"/Examinations/Details/{host.ExaminationA.Id}",
                     $"/Vaccinations/Edit/{host.VaccinationA.Id}"
                 })
        {
            var response = await client.GetAsync(url);
            HttpAssert.RedirectsToLogin(response);
            Assert.DoesNotContain("Pamuk", await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task SignedOut_PostToStatusAction_IsRefused_AndNothingChanges()
    {
        var appointment = await host.NewAppointmentAsync(host.PetA, host.VetA, 9);
        using var client = host.CreateClient();

        var response = await client.PostAsync($"/Appointments/Cancel/{appointment.Id}", new FormUrlEncodedContent([]));

        HttpAssert.RedirectsToLogin(response);
        Assert.Equal(AppointmentStatus.Pending, await host.StatusOfAsync(appointment.Id));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/Account/Login")]
    [InlineData("/Account/Register")]
    public async Task SignedOut_PublicPages_AreOpen(string url)
    {
        using var client = host.CreateClient();

        await HttpAssert.OkAsync(await client.GetAsync(url));
    }

    public static TheoryData<string> AdminOnlyPages() =>
        ["/Owners", "/Owners/Create", "/Veterinarians", "/Veterinarians/Create", "/Services", "/Specialties", "/WorkingHours"];

    [Theory]
    [MemberData(nameof(AdminOnlyPages))]
    public async Task AdminOnlyPages_OpenForAdmin_DeniedForMemberAndVeterinarian(string url)
    {
        using var admin = await host.SignInAsync(host.Admin);
        using var member = await host.SignInAsync(host.MemberA);
        using var vet = await host.SignInAsync(host.VetA);

        await HttpAssert.OkAsync(await admin.GetAsync(url));
        HttpAssert.AccessDenied(await member.GetAsync(url));
        HttpAssert.AccessDenied(await vet.GetAsync(url));
    }

    [Fact]
    public async Task AdminOnlyRecordActions_DeniedForMemberAndVeterinarian()
    {
        using var admin = await host.SignInAsync(host.Admin);
        using var member = await host.SignInAsync(host.MemberA);
        using var vet = await host.SignInAsync(host.VetA);

        // Delete pages for the member's own appointment, the vet's own examination, and owner/vet records.
        string[] urls =
        [
            $"/Appointments/Delete/{host.UpcomingA.Id}", $"/Examinations/Delete/{host.ExaminationA.Id}",
            $"/Owners/Details/{host.OwnerA.Id}", $"/Veterinarians/Details/{host.VetA.VeterinarianId}"
        ];
        foreach (var url in urls)
        {
            await HttpAssert.OkAsync(await admin.GetAsync(url));
            HttpAssert.AccessDenied(await member.GetAsync(url));
            HttpAssert.AccessDenied(await vet.GetAsync(url));
        }
    }

    [Fact]
    public async Task AdminOnlyDelete_PostedByMember_IsDenied_AndTheAppointmentStays()
    {
        var appointment = await host.NewAppointmentAsync(host.PetA, host.VetA, 10);
        using var member = await host.SignInAsync(host.MemberA);

        var response = await AuthorizationTestHost.PostFormAsync(member, $"/Appointments/Delete/{appointment.Id}");

        HttpAssert.AccessDenied(response);
        Assert.True(await host.QueryAsync(db => Task.FromResult(db.Appointments.Any(a => a.Id == appointment.Id))));
    }

    [Fact]
    public async Task VeterinarianPages_OpenForVeterinarian_DeniedForOthers()
    {
        using var admin = await host.SignInAsync(host.Admin);
        using var member = await host.SignInAsync(host.MemberA);
        using var vet = await host.SignInAsync(host.VetA);

        await HttpAssert.OkAsync(await vet.GetAsync("/MySchedule"));
        HttpAssert.AccessDenied(await admin.GetAsync("/MySchedule"));
        HttpAssert.AccessDenied(await member.GetAsync("/MySchedule"));

        // Writing an examination record is the treating veterinarian's job only.
        var create = $"/Examinations/Create?appointmentId={host.PastB.Id}";
        HttpAssert.AccessDenied(await admin.GetAsync(create));
        HttpAssert.AccessDenied(await member.GetAsync(create));
    }

    [Fact]
    public async Task MedicalRecordForms_DeniedForMembers()
    {
        using var member = await host.SignInAsync(host.MemberA);

        foreach (var url in new[]
                 {
                     "/Vaccinations/Create", $"/Vaccinations/Edit/{host.VaccinationA.Id}",
                     $"/Vaccinations/Delete/{host.VaccinationA.Id}", $"/Examinations/Edit/{host.ExaminationA.Id}"
                 })
            HttpAssert.AccessDenied(await member.GetAsync(url));
    }

    [Fact]
    public async Task BookingAndPetForms_OpenForMemberAndAdmin_DeniedForVeterinarian()
    {
        using var admin = await host.SignInAsync(host.Admin);
        using var member = await host.SignInAsync(host.MemberA);
        using var vet = await host.SignInAsync(host.VetA);

        foreach (var url in new[] { "/Appointments/Create", "/Pets/Create" })
        {
            await HttpAssert.OkAsync(await admin.GetAsync(url));
            await HttpAssert.OkAsync(await member.GetAsync(url));
            HttpAssert.AccessDenied(await vet.GetAsync(url));
        }
    }

    [Fact]
    public async Task Veterinarian_CannotEditOrDeleteAPetRecord_EvenOfOwnPatient()
    {
        using var vet = await host.SignInAsync(host.VetA);

        await HttpAssert.OkAsync(await vet.GetAsync($"/Pets/Details/{host.PetA.Id}"));
        HttpAssert.AccessDenied(await vet.GetAsync($"/Pets/Edit/{host.PetA.Id}"));
        HttpAssert.AccessDenied(await vet.GetAsync($"/Pets/Delete/{host.PetA.Id}"));
    }

    [Fact]
    public async Task Admin_SeesEveryMembersRecords()
    {
        using var admin = await host.SignInAsync(host.Admin);

        foreach (var url in new[]
                 {
                     $"/Pets/Details/{host.PetA.Id}", $"/Pets/Details/{host.PetB.Id}",
                     $"/Appointments/Details/{host.UpcomingA.Id}", $"/Appointments/Details/{host.UpcomingB.Id}",
                     $"/Examinations/Details/{host.ExaminationA.Id}", $"/Examinations/Details/{host.ExaminationB.Id}",
                     $"/Vaccinations/Edit/{host.VaccinationB.Id}"
                 })
            await HttpAssert.OkAsync(await admin.GetAsync(url));

        var pets = await HttpAssert.OkAsync(await admin.GetAsync("/Pets"));
        Assert.Contains("Pamuk", pets);
        Assert.Contains("Karabas", pets);
    }

    [Fact]
    public async Task Admin_ApprovesAnyPendingAppointment()
    {
        var appointment = await host.NewAppointmentAsync(host.PetB, host.VetB, 11);
        using var admin = await host.SignInAsync(host.Admin);

        var response = await AuthorizationTestHost.PostFormAsync(admin, $"/Appointments/Approve/{appointment.Id}");

        HttpAssert.RedirectsTo(response, $"/Appointments/Details/{appointment.Id}");
        Assert.Equal(AppointmentStatus.Approved, await host.StatusOfAsync(appointment.Id));
    }

    [Fact]
    public async Task Logout_RequiresSignIn_AndEndsTheSession()
    {
        using var anonymous = host.CreateClient();
        HttpAssert.RedirectsToLogin(await anonymous.PostAsync("/Account/Logout", new FormUrlEncodedContent([])));

        using var member = await host.SignInAsync(host.MemberA);
        var logout = await AuthorizationTestHost.PostFormAsync(member, "/Account/Logout");
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);

        HttpAssert.RedirectsToLogin(await member.GetAsync("/Pets"));
    }
}
