using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Services;

namespace VetClinic.Tests.Services;

/// <summary>
/// The IDOR rules: a member sees only his/her own pets, a veterinarian only pets with an
/// appointment with him/her, the Admin sees everything.
/// </summary>
public class PetAccessTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    [Fact]
    public async Task VisiblePets_AreLimitedByRole()
    {
        await using var db = database.CreateContext();
        var ayse = await TestData.OwnerAsync(db, "Ayşe");
        var mehmet = await TestData.OwnerAsync(db, "Mehmet");
        var pamuk = await TestData.PetAsync(db, ayse, "Pamuk");
        var boncuk = await TestData.PetAsync(db, ayse, "Boncuk");
        var karabas = await TestData.PetAsync(db, mehmet, "Karabaş");
        var vetA = await TestData.VeterinarianAsync(db, "Ali");
        var vetB = await TestData.VeterinarianAsync(db, "Zeynep");
        var service = await TestData.ServiceAsync(db, "Muayene-" + Guid.NewGuid().ToString("N")[..6]);
        await TestData.AppointmentAsync(db, pamuk, vetA, service, DateTime.Today.AddDays(3).AddHours(10));

        var petService = new PetService(db);
        var testPets = new[] { pamuk.Id, boncuk.Id, karabas.Id };

        async Task<List<int>> Visible(CurrentUser user) =>
            await petService.VisiblePets(user).Where(p => testPets.Contains(p.Id)).Select(p => p.Id).OrderBy(id => id).ToListAsync();

        Assert.Equal(new[] { pamuk.Id, boncuk.Id }.Order(), await Visible(new CurrentUser("u1", false, ayse.Id, null)));
        Assert.Equal([karabas.Id], await Visible(new CurrentUser("u2", false, mehmet.Id, null)));
        Assert.Equal([pamuk.Id], await Visible(new CurrentUser("u3", false, null, vetA.Id)));
        Assert.Empty(await Visible(new CurrentUser("u4", false, null, vetB.Id)));
        Assert.Equal(testPets.Order(), await Visible(new CurrentUser("admin", true, null, null)));
        Assert.Empty(await Visible(new CurrentUser("nobody", false, null, null)));
    }

    [Fact]
    public async Task FindVisible_ReturnsNull_ForAnotherMembersPet()
    {
        await using var db = database.CreateContext();
        var ayse = await TestData.OwnerAsync(db, "Ayşe");
        var mehmet = await TestData.OwnerAsync(db, "Mehmet");
        var karabas = await TestData.PetAsync(db, mehmet, "Karabaş");

        var petService = new PetService(db);

        Assert.Null(await petService.FindVisibleAsync(new CurrentUser("u1", false, ayse.Id, null), karabas.Id));
        Assert.NotNull(await petService.FindVisibleAsync(new CurrentUser("u2", false, mehmet.Id, null), karabas.Id));
    }

    [Fact]
    public async Task CanEdit_OnlyAdminAndOwner()
    {
        await using var db = database.CreateContext();
        var ayse = await TestData.OwnerAsync(db, "Ayşe");
        var pet = await TestData.PetAsync(db, ayse, "Pamuk");
        var vet = await TestData.VeterinarianAsync(db, "Ali");

        Assert.True(PetService.CanEdit(new CurrentUser("admin", true, null, null), pet));
        Assert.True(PetService.CanEdit(new CurrentUser("u1", false, ayse.Id, null), pet));
        Assert.False(PetService.CanEdit(new CurrentUser("u2", false, ayse.Id + 999, null), pet));
        Assert.False(PetService.CanEdit(new CurrentUser("vet", false, null, vet.Id), pet));
    }

    [Fact]
    public async Task HasHistory_IsTrueOnlyWithRecords()
    {
        await using var db = database.CreateContext();
        var owner = await TestData.OwnerAsync(db, "Can");
        var clean = await TestData.PetAsync(db, owner, "Temiz");
        var withVaccine = await TestData.PetAsync(db, owner, "Aşılı");
        var vet = await TestData.VeterinarianAsync(db, "Ali");
        await TestData.VaccinationAsync(db, withVaccine, vet, "Kuduz", DateTime.Today.AddDays(-10), null);

        var petService = new PetService(db);
        Assert.False(await petService.HasHistoryAsync(clean.Id));
        Assert.True(await petService.HasHistoryAsync(withVaccine.Id));
    }
}
