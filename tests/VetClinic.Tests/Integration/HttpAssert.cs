using System.Net;

namespace VetClinic.Tests.Integration;

/// <summary>The four answers the authorization rules can give: login, access denied, not found, success.</summary>
public static class HttpAssert
{
    private static readonly Uri Site = new("https://localhost");

    public static void RedirectsToLogin(HttpResponseMessage response) => RedirectsTo(response, "/Account/Login");

    public static void AccessDenied(HttpResponseMessage response) => RedirectsTo(response, "/Account/AccessDenied");

    public static void RedirectsTo(HttpResponseMessage response, string path)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        Assert.Equal(path, new Uri(Site, response.Headers.Location!).AbsolutePath);
    }

    public static void NotFound(HttpResponseMessage response) =>
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

    public static async Task<string> OkAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }
}
