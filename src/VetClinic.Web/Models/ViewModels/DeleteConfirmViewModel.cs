namespace VetClinic.Web.Models.ViewModels;

/// <summary>
/// Data for the shared delete confirmation box (_DeleteConfirm partial).
/// BlockedReason is filled when the record cannot be deleted (e.g. it has related records).
/// </summary>
public record DeleteConfirmViewModel(int Id, string Name, string? BlockedReason);
