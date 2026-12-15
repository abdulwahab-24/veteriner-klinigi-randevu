using Microsoft.EntityFrameworkCore;

namespace VetClinic.Tests.Integration;

/// <summary>
/// "Profilim" (member profile) over real HTTP: the member reads and changes only his/her own profile,
/// the e-mail cannot be changed, other roles are refused and invalid input is shown again with errors.
/// Uses its own instance of the authorization test host (own temporary database), so the shared
/// authorization test data is never changed.
/// </summary>
public class MemberProfileTests(AuthorizationTestHost host) : IClassFixture<AuthorizationTestHost>
{
    private static Dictionary<string, string> ValidForm(string firstName = "Ayse", string lastName = "Yilmaz") => new()
    {
        ["FirstName"] = firstName,
        ["LastName"] = lastName,
        ["Phone"] = "0555 123 45 67",
        ["Address"] = "Serdivan, Sakarya"
    };

    [Fact]
    public async Task Member_SeesOwnProfile_WithReadOnlyEmail()
    {
        using var member = await host.SignInAsync(host.MemberB);

        var page = await HttpAssert.OkAsync(await member.GetAsync("/Profile"));

        Assert.Contains("value=\"Mehmet\"", page);
        Assert.Contains(host.MemberB.Email, page);
        Assert.Matches("id=\"profile-email\"[^>]*readonly", page);
        Assert.DoesNotContain("name=\"Email\"", page);
        Assert.DoesNotContain("value=\"Ayse\"", page); // another member's profile is not shown
    }

    [Fact]
    public async Task Member_UpdatesOwnProfile_AndTheAccountName()
    {
        using var member = await host.SignInAsync(host.MemberA);

        var response = await AuthorizationTestHost.PostFormAsync(member, "/Profile", ValidForm("Ayse", "Kaya"));

        HttpAssert.RedirectsTo(response, "/Profile");
        var owner = await host.QueryAsync(db => db.Owners.Include(o => o.User).AsNoTracking().SingleAsync(o => o.Id == host.OwnerA.Id));
        Assert.Equal("Kaya", owner.LastName);
        Assert.Equal("0555 123 45 67", owner.Phone);
        Assert.Equal("Serdivan, Sakarya", owner.Address);
        Assert.Equal("Ayse Kaya", owner.User!.FullName);
        Assert.Equal("0555 123 45 67", owner.User.PhoneNumber);

        var page = await HttpAssert.OkAsync(await member.GetAsync("/Profile"));
        Assert.Contains("Profil bilgileriniz güncellendi.", page);
        Assert.Contains("value=\"Kaya\"", page);
    }

    [Fact]
    public async Task PostedIdsEmailAndStatus_AreIgnored_OnlyTheOwnProfileChanges()
    {
        using var member = await host.SignInAsync(host.MemberA);
        var form = ValidForm("Ayse", "Demir");
        form["Id"] = host.OwnerB.Id.ToString();
        form["OwnerId"] = host.OwnerB.Id.ToString();
        form["UserId"] = host.MemberB.Id;
        form["Email"] = "ele.gecirildi@test.local";
        form["IsActive"] = "false";

        // An id in the address is ignored as well: the profile always comes from the login.
        var response = await AuthorizationTestHost.PostFormAsync(member, $"/Profile/Index/{host.OwnerB.Id}", form);

        HttpAssert.RedirectsTo(response, "/Profile");
        var (ownerA, ownerB) = await host.QueryAsync(async db => (
            await db.Owners.Include(o => o.User).AsNoTracking().SingleAsync(o => o.Id == host.OwnerA.Id),
            await db.Owners.AsNoTracking().SingleAsync(o => o.Id == host.OwnerB.Id)));
        Assert.Equal("Demir", ownerA.LastName);
        Assert.True(ownerA.IsActive);
        Assert.Equal(host.MemberA.Email, ownerA.User!.Email);
        Assert.Equal("Mehmet", ownerB.FirstName);
        Assert.Equal("Test", ownerB.LastName);
        Assert.NotEqual("Serdivan, Sakarya", ownerB.Address);
    }

    [Fact]
    public async Task AnotherMembersProfile_CannotBeOpenedByChangingTheAddress()
    {
        using var member = await host.SignInAsync(host.MemberA);

        var page = await HttpAssert.OkAsync(await member.GetAsync($"/Profile/Index/{host.OwnerB.Id}"));

        Assert.DoesNotContain("value=\"Mehmet\"", page);
        Assert.DoesNotContain(host.MemberB.Email, page);
        Assert.Contains(host.MemberA.Email, page);
    }

    [Fact]
    public async Task InvalidInput_ShowsErrors_AndSavesNothing()
    {
        using var member = await host.SignInAsync(host.MemberB);
        var form = new Dictionary<string, string>
        {
            ["FirstName"] = "",
            ["LastName"] = new string('x', 51),
            ["Phone"] = "abc",
            ["Address"] = new string('y', 301)
        };

        var response = await AuthorizationTestHost.PostFormAsync(member, "/Profile", form);

        var page = await HttpAssert.OkAsync(response);
        Assert.Contains("Ad zorunludur.", page);
        Assert.Contains("Soyad en fazla 50 karakter olabilir.", page);
        Assert.Contains("Geçerli bir telefon numarası girin", page);
        Assert.Contains("Adres en fazla 300 karakter olabilir.", page);
        Assert.Contains(host.MemberB.Email, page); // the read-only e-mail is still shown
        var owner = await host.QueryAsync(db => db.Owners.AsNoTracking().SingleAsync(o => o.Id == host.OwnerB.Id));
        Assert.Equal("Mehmet", owner.FirstName);
        Assert.Equal("05550000000", owner.Phone);
    }

    [Fact]
    public async Task Form_HasClientSideValidation()
    {
        using var member = await host.SignInAsync(host.MemberB);

        var page = await HttpAssert.OkAsync(await member.GetAsync("/Profile"));

        Assert.Contains("data-val-required=\"Ad zorunludur.\"", page);
        Assert.Contains("data-val-regex-pattern=", page);
        Assert.Contains("jquery.validate", page);
    }

    [Fact]
    public async Task AdminAndVeterinarian_AreRefused()
    {
        using var admin = await host.SignInAsync(host.Admin);
        using var vet = await host.SignInAsync(host.VetA);

        foreach (var client in new[] { admin, vet })
        {
            HttpAssert.AccessDenied(await client.GetAsync("/Profile"));
            HttpAssert.AccessDenied(await AuthorizationTestHost.PostFormAsync(client, "/Profile", ValidForm("Hacker")));
        }

        Assert.False(await host.QueryAsync(db => db.Owners.AnyAsync(o => o.FirstName == "Hacker")));
    }

    [Fact]
    public async Task SignedOut_IsSentToLogin()
    {
        using var client = host.CreateClient();

        HttpAssert.RedirectsToLogin(await client.GetAsync("/Profile"));
        HttpAssert.RedirectsToLogin(await client.PostAsync("/Profile", new FormUrlEncodedContent(ValidForm("Hacker"))));
    }

    [Fact]
    public async Task Sidebar_ShowsTheProfileLink_OnlyToMembers()
    {
        using var member = await host.SignInAsync(host.MemberB);
        using var vet = await host.SignInAsync(host.VetA);

        Assert.Contains("href=\"/Profile\"", await HttpAssert.OkAsync(await member.GetAsync("/Dashboard")));
        Assert.DoesNotContain("href=\"/Profile\"", await HttpAssert.OkAsync(await vet.GetAsync("/Dashboard")));
    }
}
