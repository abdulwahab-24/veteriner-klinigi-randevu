using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Services;
using VetClinic.Web.Services.Assistant;

namespace VetClinic.Web.Controllers;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record ChatInput(Guid Chat, string Action, string? Message, Guid? Key);

[Authorize(Roles = AppRoles.Member)]
[EnableRateLimiting("assistant")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AssistantController(CurrentUserService identity, AssistantService chat,
    IAssistantModel model, ILogger<AssistantController> logger) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Status(CancellationToken ct) =>
        Json(new { ready = await model.ReadyAsync(ct) });

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(8192)]
    public async Task<IActionResult> Send([FromBody] ChatInput? input, CancellationToken ct)
    {
        if (!ModelState.IsValid || input == null || input.Chat == Guid.Empty ||
            input.Action is not ("message" or "clear" or "select" or "confirm" or "cancel") ||
            input.Message?.Length > 700 ||
            (input.Action == "message" && string.IsNullOrWhiteSpace(input.Message)) ||
            (input.Action is "select" or "confirm" && !input.Key.HasValue))
            return BadRequest(new { text = "İstek geçersiz. Mesaj sınırı 700 karakter." });
        try
        {
            var user = await identity.GetAsync(User);
            if (!user.IsMember || user.IsAdmin || user.IsVeterinarian) return Forbid();
            return Json(await chat.RespondAsync(user, input.Chat, input.Action, input.Message?.Trim(), input.Key, ct));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Assistant operation failed ({Type})", ex.GetType().Name);
            return StatusCode(503, new { text = input.Action == "confirm"
                ? "Sonuç doğrulanamadı. Tekrar denemeden önce Randevularım sayfasını kontrol edin."
                : "Asistan şu an yanıt veremiyor. Lütfen daha sonra tekrar deneyin." });
        }
    }
}
