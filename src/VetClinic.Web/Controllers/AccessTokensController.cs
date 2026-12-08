using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetClinic.Web.Services;

namespace VetClinic.Web.Controllers;

/// <summary>Each user manages his/her own access tokens for the REST API and MCP.</summary>
[Authorize]
public class AccessTokensController(AccessTokenService tokens) : Controller
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    public async Task<IActionResult> Index()
    {
        ViewData["NewToken"] = TempData["NewToken"] as string;
        return View(await tokens.ListAsync(UserId));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AccessTokenCreateInput input)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Index));
        }

        var (token, error) = await tokens.CreateAsync(UserId, input.Name, input.ValidDays);
        if (error != null)
            TempData["Error"] = error;
        else
            TempData["NewToken"] = token; // shown once on the next page, never stored in plain text

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Revoke(int id)
    {
        if (!await tokens.RevokeAsync(UserId, id))
            return NotFound();

        TempData["Success"] = "Erişim anahtarı iptal edildi.";
        return RedirectToAction(nameof(Index));
    }
}

public class AccessTokenCreateInput
{
    [Required(ErrorMessage = "Anahtara bir ad verin.")]
    [StringLength(100, ErrorMessage = "Ad en fazla 100 karakter olabilir.")]
    public string Name { get; set; } = string.Empty;

    [Range(1, 365, ErrorMessage = "Geçerlilik 1 ile 365 gün arasında olmalıdır.")]
    public int ValidDays { get; set; } = 30;
}
