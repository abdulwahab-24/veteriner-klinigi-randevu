using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Services;

namespace VetClinic.Web.Infrastructure;

/// <summary>
/// Authenticates REST API and MCP requests with "Authorization: Bearer vc_...".
/// The token is looked up by its hash; the user then gets the same roles as when logged in on the site.
/// Failures return 401 (not logged in) or 403 (logged in but not allowed) - never a redirect.
/// </summary>
public class ApiTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    AccessTokenService tokens,
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "ApiToken";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? header = Request.Headers.Authorization;
        if (string.IsNullOrEmpty(header) || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return AuthenticateResult.NoResult();

        var userId = await tokens.ValidateAsync(header["Bearer ".Length..].Trim());
        if (userId == null)
            return AuthenticateResult.Fail("Geçersiz veya süresi dolmuş erişim anahtarı.");

        var user = await userManager.FindByIdAsync(userId);
        if (user == null || await userManager.IsLockedOutAsync(user))
            return AuthenticateResult.Fail("Kullanıcı hesabı kullanılamıyor.");

        var principal = await signInManager.CreateUserPrincipalAsync(user);
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = "Bearer";
        return Task.CompletedTask;
    }
}
