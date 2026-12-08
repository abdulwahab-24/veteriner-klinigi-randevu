using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetClinic.Web.Infrastructure;
using VetClinic.Web.Services;

namespace VetClinic.Web.Controllers.Api;

/// <summary>
/// Common settings for the REST API: JSON, automatic 400 for invalid input ([ApiController]) and
/// token authentication only. Cookies are not accepted here, so the API is not open to CSRF.
/// </summary>
[ApiController]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = ApiTokenAuthenticationHandler.SchemeName)]
public abstract class ApiControllerBase(CurrentUserService currentUserService) : ControllerBase
{
    protected Task<CurrentUser> GetCurrentUserAsync() => currentUserService.GetAsync(User);

    /// <summary>400 with a Turkish explanation in RFC 7807 "problem details" format.</summary>
    protected ObjectResult BadRequestProblem(string detail) =>
        Problem(title: "İstek işlenemedi", detail: detail, statusCode: StatusCodes.Status400BadRequest);

    protected ObjectResult NotFoundProblem(string detail) =>
        Problem(title: "Bulunamadı", detail: detail, statusCode: StatusCodes.Status404NotFound);
}
