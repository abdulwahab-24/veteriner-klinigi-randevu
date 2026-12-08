using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetClinic.Web.Controllers;

namespace VetClinic.Tests.Security;

/// <summary>
/// Checks every MVC controller by reflection, so a new page cannot forget the basic protections:
/// login required (except the public pages) and an anti-forgery token on every form POST.
/// </summary>
public class ControllerSecurityTests
{
    private static readonly Type[] PublicControllers = [typeof(HomeController), typeof(AccountController)];

    private static IEnumerable<Type> MvcControllers() =>
        typeof(HomeController).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(Controller).IsAssignableFrom(t));

    public static TheoryData<string> ProtectedControllerNames()
    {
        var data = new TheoryData<string>();
        foreach (var type in MvcControllers().Where(t => !PublicControllers.Contains(t)))
            data.Add(type.Name);
        return data;
    }

    [Theory]
    [MemberData(nameof(ProtectedControllerNames))]
    public void NonPublicControllers_RequireLogin(string controllerName)
    {
        var type = MvcControllers().Single(t => t.Name == controllerName);

        Assert.NotNull(type.GetCustomAttribute<AuthorizeAttribute>(inherit: true));
        Assert.DoesNotContain(type.GetMethods(), m => m.GetCustomAttribute<AllowAnonymousAttribute>() != null);
    }

    [Fact]
    public void EveryFormPost_ValidatesAntiForgeryToken()
    {
        var postActions = MvcControllers()
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Where(m => m.GetCustomAttribute<HttpPostAttribute>() != null)
            .ToList();

        Assert.NotEmpty(postActions);
        Assert.All(postActions, action =>
            Assert.True(action.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>() != null,
                $"{action.DeclaringType!.Name}.{action.Name} is a POST action without [ValidateAntiForgeryToken]"));
    }

    [Fact]
    public void AccountLogout_RequiresLogin()
    {
        var logout = typeof(AccountController).GetMethod(nameof(AccountController.Logout))!;
        Assert.NotNull(logout.GetCustomAttribute<AuthorizeAttribute>());
    }
}
