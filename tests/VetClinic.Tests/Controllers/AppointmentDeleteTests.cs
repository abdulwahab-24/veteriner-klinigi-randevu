using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Controllers;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Models.ViewModels;
using VetClinic.Web.Services;

namespace VetClinic.Tests.Controllers;

/// <summary>
/// Appointment delete (Admin only): the confirmation page, the delete itself, and the rule that an
/// appointment with an examination record is kept. Runs the real controller and service against a
/// temporary SQL Server database created from the migrations.
/// </summary>
public class AppointmentDeleteTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static AppointmentsController CreateController(VetClinicDbContext db) =>
        new(db, new CurrentUserService(db), new PetService(db), new AppointmentService(db))
        {
            TempData = new TempDataDictionary(new DefaultHttpContext(), new NoTempDataStore())
        };

    private static async Task<Appointment> AppointmentAsync(VetClinicDbContext db, string petName = "Pamuk")
    {
        var vet = await TestData.VeterinarianAsync(db, "Ali");
        var service = await TestData.ServiceAsync(db, "Hizmet-" + Guid.NewGuid().ToString("N")[..8]);
        var pet = await TestData.PetAsync(db, await TestData.OwnerAsync(db, "Ayşe"), petName);
        return await TestData.AppointmentAsync(db, pet, vet, service, DateTime.Today.AddDays(5).AddHours(10));
    }

    private static async Task<ExaminationRecord> ExaminationAsync(VetClinicDbContext db, Appointment appointment)
    {
        var record = new ExaminationRecord
        {
            AppointmentId = appointment.Id,
            PetId = appointment.PetId,
            VeterinarianId = appointment.VeterinarianId,
            ExaminationDate = appointment.StartDateTime,
            Diagnosis = "Kontrol",
            CreatedAt = DateTime.Now
        };
        db.ExaminationRecords.Add(record);
        await db.SaveChangesAsync();
        return record;
    }

    [Fact]
    public async Task ConfirmationPage_NamesTheAppointment_AndAllowsDelete()
    {
        await using var db = database.CreateContext();
        var appointment = await AppointmentAsync(db, "Boncuk");

        var result = await CreateController(db).Delete(appointment.Id);

        var model = Assert.IsType<DeleteConfirmViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.Equal(appointment.Id, model.Id);
        Assert.StartsWith("Boncuk - ", model.Name);
        Assert.Null(model.BlockedReason);
    }

    [Fact]
    public async Task Delete_RemovesOnlyThatAppointment_AndReturnsToTheList()
    {
        await using var db = database.CreateContext();
        var appointment = await AppointmentAsync(db);
        var other = await AppointmentAsync(db);
        var controller = CreateController(db);

        var result = await controller.DeleteConfirmed(appointment.Id);

        Assert.Equal(nameof(AppointmentsController.Index), Assert.IsType<RedirectToActionResult>(result).ActionName);
        Assert.Equal("Randevu silindi.", controller.TempData["Success"]);
        await using var check = database.CreateContext();
        Assert.False(await check.Appointments.AnyAsync(a => a.Id == appointment.Id));
        Assert.True(await check.Appointments.AnyAsync(a => a.Id == other.Id));
    }

    [Fact]
    public async Task ConfirmationPage_WithExamination_ExplainsWhyItCannotBeDeleted()
    {
        await using var db = database.CreateContext();
        var appointment = await AppointmentAsync(db);
        await ExaminationAsync(db, appointment);

        var result = await CreateController(db).Delete(appointment.Id);

        var model = Assert.IsType<DeleteConfirmViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.Equal(AppointmentService.DeleteBlockedByExamination, model.BlockedReason);
    }

    [Fact]
    public async Task Delete_WithExamination_KeepsAppointmentAndExamination()
    {
        await using var db = database.CreateContext();
        var appointment = await AppointmentAsync(db);
        var examination = await ExaminationAsync(db, appointment);
        var controller = CreateController(db);

        // A direct POST, as if the confirmation page had been skipped.
        var result = await controller.DeleteConfirmed(appointment.Id);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AppointmentsController.Details), redirect.ActionName);
        Assert.Equal(AppointmentService.DeleteBlockedByExamination, controller.TempData["Error"]);
        await using var check = database.CreateContext();
        Assert.True(await check.Appointments.AnyAsync(a => a.Id == appointment.Id));
        Assert.True(await check.ExaminationRecords.AnyAsync(e => e.Id == examination.Id && e.AppointmentId == appointment.Id));
    }

    [Fact]
    public async Task UnknownAppointment_ReturnsNotFound()
    {
        await using var db = database.CreateContext();
        var controller = CreateController(db);

        Assert.IsType<NotFoundResult>(await controller.Delete(int.MaxValue));
        Assert.IsType<NotFoundResult>(await controller.DeleteConfirmed(int.MaxValue));
    }

    [Theory]
    [InlineData(nameof(AppointmentsController.Delete))]
    [InlineData(nameof(AppointmentsController.DeleteConfirmed))]
    public void DeleteActions_AreForTheAdminOnly(string actionName)
    {
        var action = typeof(AppointmentsController).GetMethod(actionName)!;

        var authorize = Assert.Single(action.GetCustomAttributes<AuthorizeAttribute>());
        Assert.Equal(AppRoles.Admin, authorize.Roles);
    }

    [Fact]
    public void DeletePost_RequiresPostAndAntiForgeryToken()
    {
        var action = typeof(AppointmentsController).GetMethod(nameof(AppointmentsController.DeleteConfirmed))!;

        Assert.NotNull(action.GetCustomAttribute<HttpPostAttribute>());
        Assert.NotNull(action.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        Assert.Equal("Delete", action.GetCustomAttribute<ActionNameAttribute>()?.Name);
    }

    /// <summary>TempData without cookies or session: the tests read the messages from the dictionary.</summary>
    private sealed class NoTempDataStore : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
}
