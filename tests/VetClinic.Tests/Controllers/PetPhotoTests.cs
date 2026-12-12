using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using VetClinic.Web.Controllers;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;
using VetClinic.Web.Services;

namespace VetClinic.Tests.Controllers;

/// <summary>
/// Optional pet photo: only real JPEG/PNG/WebP files up to 2 MB are stored, a new photo replaces the
/// old one, and a photo is served only to users who may see the pet. Photos go to a temporary folder.
/// </summary>
public sealed class PetPhotoTests(TestDatabase database) : IClassFixture<TestDatabase>, IDisposable
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F'];

    private readonly string directory = Path.Combine(Path.GetTempPath(), "vetclinic-photo-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }

    private static FormFile Upload(byte[] bytes, string fileName = "foto.png") =>
        new(new MemoryStream(bytes), 0, bytes.Length, "Photo", fileName);

    // ----- Store -----

    [Fact]
    public async Task Store_SavesAndReplacesThePhoto_AndDeletesIt()
    {
        var store = new PetPhotoStore(directory);

        await store.SaveAsync(7, await PetPhotoStore.ReadAsync(Upload(Png)));
        Assert.Equal("image/png", store.Find(7)!.ContentType);

        await store.SaveAsync(7, await PetPhotoStore.ReadAsync(Upload(Jpeg, "foto.jpg")));
        Assert.Equal("image/jpeg", store.Find(7)!.ContentType);
        Assert.Single(Directory.GetFiles(directory)); // the old PNG was removed

        store.Delete(7);
        Assert.Null(store.Find(7));
    }

    [Fact]
    public async Task Store_RejectsFilesThatAreNotImages_EvenWithAnImageName()
    {
        var upload = await PetPhotoStore.ReadAsync(Upload("<script>alert(1)</script>"u8.ToArray(), "foto.png"));

        Assert.Equal("Yalnızca JPEG, PNG veya WebP biçiminde fotoğraf yüklenebilir.", upload.Error);
    }

    [Fact]
    public async Task Store_RejectsEmptyAndTooLargeFiles()
    {
        Assert.Equal("Seçilen dosya boş.", (await PetPhotoStore.ReadAsync(Upload([]))).Error);

        var large = new byte[PetPhotoStore.MaxBytes + 1];
        Png.CopyTo(large, 0);
        Assert.Equal("Fotoğraf en fazla 2 MB olabilir.", (await PetPhotoStore.ReadAsync(Upload(large))).Error);
    }

    // ----- Controller -----

    private PetsController ControllerFor(VetClinicDbContext db, ApplicationUser user, string role) =>
        new(db, new CurrentUserService(db), new PetService(db), new VaccinationService(db, new PetService(db)), new PetPhotoStore(directory))
        {
            TempData = new TempDataDictionary(new DefaultHttpContext(), new NoTempDataStore()),
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.NameIdentifier, user.Id), new Claim(ClaimTypes.Role, role)], "Test"))
                }
            }
        };

    private static async Task<(Owner Owner, ApplicationUser User)> MemberAsync(VetClinicDbContext db, string name)
    {
        var user = await TestData.UserAsync(db, $"{name.ToLowerInvariant()}.{Guid.NewGuid():N}@test");
        return (await TestData.OwnerAsync(db, name, user.Id), user);
    }

    private static PetFormViewModel Form(Pet pet, IFormFile? photo = null, bool removePhoto = false) => new()
    {
        Name = pet.Name,
        Species = pet.Species,
        BirthDate = pet.BirthDate,
        WeightKg = pet.WeightKg,
        IsActive = true,
        Photo = photo,
        RemovePhoto = removePhoto
    };

    [Fact]
    public async Task Owner_UploadsSeesAndRemovesThePhoto()
    {
        await using var db = database.CreateContext();
        var (owner, user) = await MemberAsync(db, "Ayşe");
        var pet = await TestData.PetAsync(db, owner, "Pamuk");
        var controller = ControllerFor(db, user, AppRoles.Member);

        Assert.IsType<RedirectToActionResult>(await controller.Edit(pet.Id, Form(pet, Upload(Png))));

        var file = Assert.IsType<PhysicalFileResult>(await controller.Photo(pet.Id));
        Assert.Equal("image/png", file.ContentType);
        Assert.Equal("private, no-cache", controller.Response.Headers.CacheControl.ToString());

        Assert.IsType<RedirectToActionResult>(await controller.Edit(pet.Id, Form(pet, removePhoto: true)));
        Assert.IsType<NotFoundResult>(await controller.Photo(pet.Id));
    }

    [Fact]
    public async Task InvalidPhoto_IsShownAsAFormError_AndNothingIsStored()
    {
        await using var db = database.CreateContext();
        var (owner, user) = await MemberAsync(db, "Ayşe");
        var pet = await TestData.PetAsync(db, owner, "Pamuk");
        var controller = ControllerFor(db, user, AppRoles.Member);

        var result = await controller.Edit(pet.Id, Form(pet, Upload("düz metin"u8.ToArray(), "foto.jpg")));

        Assert.Equal("Form", Assert.IsType<ViewResult>(result).ViewName);
        Assert.True(controller.ModelState.ContainsKey(nameof(PetFormViewModel.Photo)));
        Assert.Null(new PetPhotoStore(directory).Find(pet.Id));
    }

    [Fact]
    public async Task Member_GetsNotFound_ForThePhotoOfAnotherMembersPet()
    {
        await using var db = database.CreateContext();
        var (otherOwner, _) = await MemberAsync(db, "Mehmet");
        var pet = await TestData.PetAsync(db, otherOwner, "Karabaş");
        await new PetPhotoStore(directory).SaveAsync(pet.Id, await PetPhotoStore.ReadAsync(Upload(Png)));
        var (_, user) = await MemberAsync(db, "Ayşe");

        Assert.IsType<NotFoundResult>(await ControllerFor(db, user, AppRoles.Member).Photo(pet.Id));
    }

    /// <summary>TempData without cookies or session: the tests read the messages from the dictionary.</summary>
    private sealed class NoTempDataStore : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
}
