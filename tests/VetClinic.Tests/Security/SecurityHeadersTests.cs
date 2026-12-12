using Microsoft.AspNetCore.Http;
using VetClinic.Web.Infrastructure;

namespace VetClinic.Tests.Security;

public class SecurityHeadersTests
{
    [Fact]
    public async Task AddsSecurityHeaders_AndCallsNextStep()
    {
        var context = new DefaultHttpContext();
        var nextCalled = false;
        var middleware = new SecurityHeadersMiddleware(_ => { nextCalled = true; return Task.CompletedTask; });

        await middleware.InvokeAsync(context);

        Assert.True(nextCalled);
        Assert.Equal("nosniff", context.Response.Headers["X-Content-Type-Options"]);
        Assert.Equal("DENY", context.Response.Headers["X-Frame-Options"]);
        Assert.Equal("strict-origin-when-cross-origin", context.Response.Headers["Referrer-Policy"]);
    }

    [Fact]
    public async Task DoesNotOverwriteHeaderThatIsAlreadySet()
    {
        var context = new DefaultHttpContext();
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        var middleware = new SecurityHeadersMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);

        Assert.Equal("no-referrer", context.Response.Headers["Referrer-Policy"]);
        Assert.Equal("nosniff", context.Response.Headers["X-Content-Type-Options"]);
    }
}
