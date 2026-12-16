using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Services;

namespace VetClinic.Tests.Integration;

/// <summary>
/// Authorization of the features added on 11-12 December, over real HTTP (their own tests call the
/// controllers directly, without the login, role and anti-forgery pipeline):
/// appointment reschedule (Appointments/Edit) and the protected pet photo (upload through Pets/Edit,
/// display through Pets/Photo). Uses its own instance of the authorization test host (own temporary
/// database), because successful reschedules and uploads change data. Photos go to a temporary folder,
/// never to the web project's App_Data.
/// </summary>
public class RescheduleAndPhotoAuthorizationTests(AuthorizationTestHost host) : IClassFixture<AuthorizationTestHost>
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F'];

    /// <summary>A Monday at least 10 days ahead (the clinic is open, no other test data on that day).</summary>
    private static readonly DateOnly Monday = NextMonday();

    private static DateOnly NextMonday()
    {
        var day = DateOnly.FromDateTime(DateTime.Today.AddDays(10));
        while (day.DayOfWeek != DayOfWeek.Monday)
            day = day.AddDays(1);
        return day;
    }

    // ----- Reschedule (Appointments/Edit) -----

    [Fact]
    public async Task SignedOut_Reschedule_RedirectsToLogin_AndTheAppointmentStays()
    {
        await EnsureSchedulesAsync();
        var appointment = await host.NewAppointmentAsync(host.PetA, host.VetA, 9);
        using var client = host.CreateClient();

        HttpAssert.RedirectsToLogin(await client.GetAsync($"/Appointments/Edit/{appointment.Id}"));
        HttpAssert.RedirectsToLogin(await client.PostAsync($"/Appointments/Edit/{appointment.Id}",
            new FormUrlEncodedContent(RescheduleForm(host.VetA, 9, 0))));

        await AssertNotMovedAsync(appointment);
    }

    [Fact]
    public async Task Member_ReschedulingAnotherMembersAppointment_Gets404_AndNothingMoves()
    {
        await EnsureSchedulesAsync();
        var appointment = await host.NewAppointmentAsync(host.PetB, host.VetB, 10);
        using var member = await host.SignInAsync(host.MemberA);

        HttpAssert.NotFound(await member.GetAsync($"/Appointments/Edit/{appointment.Id}?date={Monday:yyyy-MM-dd}"));
        HttpAssert.NotFound(await AuthorizationTestHost.PostFormAsync(member, $"/Appointments/Edit/{appointment.Id}",
            RescheduleForm(host.VetB, 11, 0)));
        // Moving it into the member's "own" veterinarian's calendar does not help either.
        HttpAssert.NotFound(await AuthorizationTestHost.PostFormAsync(member, $"/Appointments/Edit/{appointment.Id}",
            RescheduleForm(host.VetA, 11, 0)));

        await AssertNotMovedAsync(appointment);
    }

    [Fact]
    public async Task Member_ReschedulesOwnAppointment_AndItNeedsApprovalAgain()
    {
        await EnsureSchedulesAsync();
        var appointment = await host.NewAppointmentAsync(host.PetA, host.VetA, 11);
        using var member = await host.SignInAsync(host.MemberA);

        await HttpAssert.OkAsync(await member.GetAsync($"/Appointments/Edit/{appointment.Id}?date={Monday:yyyy-MM-dd}"));
        var response = await AuthorizationTestHost.PostFormAsync(member, $"/Appointments/Edit/{appointment.Id}",
            RescheduleForm(host.VetA, 9, 0));

        HttpAssert.RedirectsTo(response, $"/Appointments/Details/{appointment.Id}");
        var moved = await LoadAsync(appointment.Id);
        Assert.Equal(Monday.ToDateTime(new TimeOnly(9, 0)), moved.StartDateTime);
        Assert.Equal(host.VetA.VeterinarianId, moved.VeterinarianId);
        Assert.Equal(AppointmentStatus.Pending, moved.Status);
    }

    [Fact]
    public async Task Veterinarian_ReschedulingAnotherVeterinariansAppointment_Gets404_AndNothingMoves()
    {
        await EnsureSchedulesAsync();
        var appointment = await host.NewAppointmentAsync(host.PetB, host.VetB, 12);
        using var vet = await host.SignInAsync(host.VetA);

        HttpAssert.NotFound(await vet.GetAsync($"/Appointments/Edit/{appointment.Id}"));
        HttpAssert.NotFound(await AuthorizationTestHost.PostFormAsync(vet, $"/Appointments/Edit/{appointment.Id}",
            RescheduleForm(host.VetA, 13, 0)));
        HttpAssert.NotFound(await AuthorizationTestHost.PostFormAsync(vet, $"/Appointments/Edit/{appointment.Id}",
            RescheduleForm(host.VetB, 13, 0)));

        await AssertNotMovedAsync(appointment);
    }

    [Fact]
    public async Task Veterinarian_CannotMoveOwnAppointmentIntoAnotherVeterinariansCalendar_ButCanMoveItInOwn()
    {
        await EnsureSchedulesAsync();
        var appointment = await host.NewAppointmentAsync(host.PetA, host.VetA, 13);
        using var vet = await host.SignInAsync(host.VetA);

        var refused = await AuthorizationTestHost.PostFormAsync(vet, $"/Appointments/Edit/{appointment.Id}",
            RescheduleForm(host.VetB, 14, 0));
        Assert.Contains("kendi takviminizde", await HttpAssert.OkAsync(refused));
        await AssertNotMovedAsync(appointment);

        var moved = await AuthorizationTestHost.PostFormAsync(vet, $"/Appointments/Edit/{appointment.Id}",
            RescheduleForm(host.VetA, 10, 0));
        HttpAssert.RedirectsTo(moved, $"/Appointments/Details/{appointment.Id}");
        var row = await LoadAsync(appointment.Id);
        Assert.Equal(Monday.ToDateTime(new TimeOnly(10, 0)), row.StartDateTime);
        Assert.Equal(host.VetA.VeterinarianId, row.VeterinarianId);
    }

    [Fact]
    public async Task Admin_ReschedulesAnyMembersAppointment_ToAnotherVeterinarian()
    {
        await EnsureSchedulesAsync();
        var appointment = await host.NewAppointmentAsync(host.PetB, host.VetB, 14);
        using var admin = await host.SignInAsync(host.Admin);

        var response = await AuthorizationTestHost.PostFormAsync(admin, $"/Appointments/Edit/{appointment.Id}",
            RescheduleForm(host.VetA, 15, 0));

        HttpAssert.RedirectsTo(response, $"/Appointments/Details/{appointment.Id}");
        var row = await LoadAsync(appointment.Id);
        Assert.Equal(Monday.ToDateTime(new TimeOnly(15, 0)), row.StartDateTime);
        Assert.Equal(host.VetA.VeterinarianId, row.VeterinarianId);
    }

    // ----- Pet photo (Pets/Edit upload, Pets/Photo display) -----

    [Fact]
    public async Task PetPhoto_IsServedOnlyToUsersWhoMaySeeThePet_AndOnlyTheOwnerCanReplaceIt()
    {
        var (factory, directory) = PhotoHost();
        try
        {
            using var memberA = await host.SignInAsync(host.MemberA, factory);
            using var memberB = await host.SignInAsync(host.MemberB, factory);
            using var vetA = await host.SignInAsync(host.VetA, factory);
            using var vetB = await host.SignInAsync(host.VetB, factory);
            using var admin = await host.SignInAsync(host.Admin, factory);
            using var anonymous = host.CreateClient(factory);
            var url = $"/Pets/Edit/{host.PetA.Id}";

            HttpAssert.RedirectsTo(await AuthorizationTestHost.PostMultipartAsync(memberA, url, PetForm("Pamuk"), "Photo", "pamuk.png", Png, "image/png"),
                $"/Pets/Details/{host.PetA.Id}");

            // Display: the owner, the treating veterinarian and the Admin; nobody else.
            foreach (var client in new[] { memberA, vetA, admin })
            {
                var photo = await client.GetAsync($"/Pets/Photo/{host.PetA.Id}");
                await HttpAssert.OkAsync(photo);
                Assert.Equal("image/png", photo.Content.Headers.ContentType?.MediaType);
            }
            HttpAssert.NotFound(await memberB.GetAsync($"/Pets/Photo/{host.PetA.Id}"));
            HttpAssert.NotFound(await vetB.GetAsync($"/Pets/Photo/{host.PetA.Id}"));
            HttpAssert.RedirectsToLogin(await anonymous.GetAsync($"/Pets/Photo/{host.PetA.Id}"));

            // Replacing it: another member and another veterinarian get 404, the treating veterinarian may only look.
            HttpAssert.NotFound(await AuthorizationTestHost.PostMultipartAsync(memberB, url, PetForm("Pamuk"), "Photo", "x.jpg", Jpeg, "image/jpeg"));
            HttpAssert.NotFound(await AuthorizationTestHost.PostMultipartAsync(vetB, url, PetForm("Pamuk"), "Photo", "x.jpg", Jpeg, "image/jpeg"));
            HttpAssert.AccessDenied(await AuthorizationTestHost.PostMultipartAsync(vetA, url, PetForm("Pamuk"), "Photo", "x.jpg", Jpeg, "image/jpeg"));
            using var anonymousContent = new MultipartFormDataContent { { new ByteArrayContent(Jpeg), "Photo", "x.jpg" } };
            HttpAssert.RedirectsToLogin(await anonymous.PostAsync(url, anonymousContent));

            Assert.Equal("image/png", new PetPhotoStore(directory).Find(host.PetA.Id)?.ContentType);
        }
        finally
        {
            await DisposePhotoHostAsync(factory, directory);
        }
    }

    [Fact]
    public async Task AnotherMembersPetPhoto_CannotBeRemovedOrReplaced_ByChangingTheId()
    {
        var (factory, directory) = PhotoHost();
        try
        {
            using var admin = await host.SignInAsync(host.Admin, factory);
            using var memberA = await host.SignInAsync(host.MemberA, factory);
            using var memberB = await host.SignInAsync(host.MemberB, factory);
            var url = $"/Pets/Edit/{host.PetB.Id}";

            // The Admin may upload for any pet (the Admin form also posts the owner).
            var adminForm = PetForm("Karabas", "Dog");
            adminForm["OwnerId"] = host.OwnerB.Id.ToString();
            HttpAssert.RedirectsTo(await AuthorizationTestHost.PostMultipartAsync(admin, url, adminForm, "Photo", "k.jpg", Jpeg, "image/jpeg"),
                $"/Pets/Details/{host.PetB.Id}");

            var remove = PetForm("Karabas", "Dog");
            remove["RemovePhoto"] = "true";
            HttpAssert.NotFound(await AuthorizationTestHost.PostFormAsync(memberA, url, remove));
            HttpAssert.NotFound(await AuthorizationTestHost.PostMultipartAsync(memberA, url, PetForm("Karabas", "Dog"), "Photo", "p.png", Png, "image/png"));

            var stored = new PetPhotoStore(directory).Find(host.PetB.Id);
            Assert.NotNull(stored);
            Assert.Equal("image/jpeg", stored.ContentType);
            Assert.Equal("Karabas", await host.QueryAsync(db => db.Pets.Where(p => p.Id == host.PetB.Id).Select(p => p.Name).SingleAsync()));

            var photo = await memberB.GetAsync($"/Pets/Photo/{host.PetB.Id}");
            await HttpAssert.OkAsync(photo);
            Assert.Equal(Jpeg, await photo.Content.ReadAsByteArrayAsync());
        }
        finally
        {
            await DisposePhotoHostAsync(factory, directory);
        }
    }

    // ----- Helpers -----

    /// <summary>Both veterinarians offer the test service and work on Mondays 09:00-17:00 (added once).</summary>
    private async Task EnsureSchedulesAsync()
    {
        await host.QueryAsync(async db =>
        {
            foreach (var vetId in new[] { host.VetA.VeterinarianId!.Value, host.VetB.VeterinarianId!.Value })
            {
                if (!await db.VeterinarianClinicServices.AnyAsync(s => s.VeterinarianId == vetId && s.ServiceId == host.Service.Id))
                    db.VeterinarianClinicServices.Add(new VeterinarianClinicService { VeterinarianId = vetId, ServiceId = host.Service.Id });
                if (!await db.VeterinarianAvailabilities.AnyAsync(a => a.VeterinarianId == vetId && a.DayOfWeek == DayOfWeek.Monday))
                    db.VeterinarianAvailabilities.Add(new VeterinarianAvailability
                    {
                        VeterinarianId = vetId, DayOfWeek = DayOfWeek.Monday, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(17, 0)
                    });
            }
            return await db.SaveChangesAsync();
        });
    }

    private static Dictionary<string, string> RescheduleForm(TestUser vet, int hour, int minute) => new()
    {
        ["Date"] = Monday.ToString("yyyy-MM-dd"),
        ["VeterinarianId"] = vet.VeterinarianId!.Value.ToString(),
        ["Slot"] = $"{vet.VeterinarianId}|{Monday:yyyy-MM-dd}T{hour:00}:{minute:00}"
    };

    private static Dictionary<string, string> PetForm(string name, string species = "Cat") => new()
    {
        ["Name"] = name, ["Species"] = species, ["BirthDate"] = "2022-01-01", ["WeightKg"] = "4", ["IsActive"] = "true"
    };

    private Task<Appointment> LoadAsync(int id) =>
        host.QueryAsync(db => db.Appointments.AsNoTracking().SingleAsync(a => a.Id == id));

    private async Task AssertNotMovedAsync(Appointment original)
    {
        var row = await LoadAsync(original.Id);
        Assert.Equal(original.StartDateTime, row.StartDateTime);
        Assert.Equal(original.VeterinarianId, row.VeterinarianId);
        Assert.Equal(AppointmentStatus.Pending, row.Status);
        Assert.Null(row.StatusReason);
    }

    /// <summary>The same application with the photo store in a temporary folder.</summary>
    private (WebApplicationFactory<Program> Factory, string Directory) PhotoHost()
    {
        var directory = Path.Combine(Path.GetTempPath(), "vetclinic-authz-photos-" + Guid.NewGuid().ToString("N"));
        var factory = host.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<PetPhotoStore>();
            services.AddSingleton(new PetPhotoStore(directory));
        }));
        return (factory, directory);
    }

    private static async Task DisposePhotoHostAsync(WebApplicationFactory<Program> factory, string directory)
    {
        await factory.DisposeAsync();
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }
}
