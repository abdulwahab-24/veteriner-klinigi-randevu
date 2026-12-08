using VetClinic.Web.Services;

namespace VetClinic.Tests.Services;

public class VaccinationServiceTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    [Fact]
    public async Task Schedule_UsesLatestDosePerVaccine_AndSplitsUpcomingAndOverdue()
    {
        await using var db = database.CreateContext();
        var owner = await TestData.OwnerAsync(db, "Ayşe");
        var pet = await TestData.PetAsync(db, owner, "Pamuk");
        var vet = await TestData.VeterinarianAsync(db, "Ali");
        var today = DateOnly.FromDateTime(DateTime.Today);

        // Rabies: an old dose whose next date passed, then a newer dose -> only the newer one counts.
        await TestData.VaccinationAsync(db, pet, vet, "Kuduz", DateTime.Today.AddYears(-1), today.AddDays(-5));
        await TestData.VaccinationAsync(db, pet, vet, "Kuduz", DateTime.Today.AddDays(-2), today.AddDays(363));
        // Combination vaccine: due in 10 days.
        await TestData.VaccinationAsync(db, pet, vet, "Karma", DateTime.Today.AddDays(-20), today.AddDays(10));
        // Internal parasite: next dose already late.
        await TestData.VaccinationAsync(db, pet, vet, "İç Parazit", DateTime.Today.AddDays(-100), today.AddDays(-3));

        var service = new VaccinationService(db, new PetService(db));
        var schedule = await service.GetScheduleAsync(new CurrentUser("u", false, owner.Id, null), pet.Id);

        Assert.NotNull(schedule);
        Assert.Equal("Pamuk", schedule.PetName);
        Assert.Equal(4, schedule.History.Count);
        Assert.True(schedule.History[0].AdministeredDate >= schedule.History[^1].AdministeredDate, "history is newest first");

        Assert.Equal(["Karma", "Kuduz"], schedule.Upcoming.Select(d => d.VaccineName));
        Assert.Equal(10, schedule.Upcoming[0].DaysLeft);

        var overdue = Assert.Single(schedule.Overdue);
        Assert.Equal("İç Parazit", overdue.VaccineName);
        Assert.Equal(-3, overdue.DaysLeft);
    }

    [Fact]
    public async Task Schedule_IsNull_ForAnotherMembersPet()
    {
        await using var db = database.CreateContext();
        var ayse = await TestData.OwnerAsync(db, "Ayşe");
        var mehmet = await TestData.OwnerAsync(db, "Mehmet");
        var karabas = await TestData.PetAsync(db, mehmet, "Karabaş");

        var service = new VaccinationService(db, new PetService(db));

        Assert.Null(await service.GetScheduleAsync(new CurrentUser("u", false, ayse.Id, null), karabas.Id));
    }

    [Fact]
    public async Task SchedulesByPetName_IgnoresCase_AndOnlyReturnsOwnPets()
    {
        await using var db = database.CreateContext();
        var ayse = await TestData.OwnerAsync(db, "Ayşe");
        var mehmet = await TestData.OwnerAsync(db, "Mehmet");
        var name = "Duman" + Guid.NewGuid().ToString("N")[..5];
        var mine = await TestData.PetAsync(db, ayse, name);
        await TestData.PetAsync(db, mehmet, name); // same name, other owner

        var service = new VaccinationService(db, new PetService(db));
        var result = await service.GetSchedulesByPetNameAsync(new CurrentUser("u", false, ayse.Id, null), name.ToUpperInvariant());

        var schedule = Assert.Single(result);
        Assert.Equal(mine.Id, schedule.PetId);
    }
}
