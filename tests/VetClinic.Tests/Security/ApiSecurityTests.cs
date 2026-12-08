using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetClinic.Web.Controllers.Api;
using VetClinic.Web.Infrastructure;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Tests.Security;

/// <summary>
/// The REST API must only accept personal access tokens (never the login cookie, which would allow
/// CSRF), and reports must be Admin-only. Checked by reflection so new API controllers cannot forget it.
/// </summary>
public class ApiSecurityTests
{
    private static IEnumerable<Type> ApiControllers() =>
        typeof(ApiControllerBase).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ControllerBase).IsAssignableFrom(t)
                        && !typeof(Controller).IsAssignableFrom(t));

    [Fact]
    public void EveryApiController_UsesTheTokenOnlyBaseClass()
    {
        var controllers = ApiControllers().ToList();

        Assert.NotEmpty(controllers);
        Assert.All(controllers, c => Assert.True(typeof(ApiControllerBase).IsAssignableFrom(c), $"{c.Name} must inherit ApiControllerBase"));
    }

    [Fact]
    public void ApiBase_RequiresTokenScheme_AndHasNoAnonymousActions()
    {
        var authorize = typeof(ApiControllerBase).GetCustomAttribute<AuthorizeAttribute>(inherit: true);
        Assert.NotNull(authorize);
        Assert.Equal(ApiTokenAuthenticationHandler.SchemeName, authorize.AuthenticationSchemes);

        var anonymous = ApiControllers()
            .SelectMany(c => c.GetMethods())
            .Where(m => m.GetCustomAttribute<AllowAnonymousAttribute>() != null);
        Assert.Empty(anonymous);
    }

    [Fact]
    public void Reports_AreAdminOnly()
    {
        var authorize = typeof(ReportsApiController).GetCustomAttribute<AuthorizeAttribute>(inherit: false);
        Assert.NotNull(authorize);
        Assert.Equal(AppRoles.Admin, authorize.Roles);
        Assert.Equal(ApiTokenAuthenticationHandler.SchemeName, authorize.AuthenticationSchemes);
    }
}
