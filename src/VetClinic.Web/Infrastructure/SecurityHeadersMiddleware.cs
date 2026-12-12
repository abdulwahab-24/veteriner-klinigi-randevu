namespace VetClinic.Web.Infrastructure;

/// <summary>
/// Adds basic browser security headers to every response (pages, API, MCP, static files and
/// uploaded pet photos):
/// - X-Content-Type-Options: the browser must trust the Content-Type and never "sniff" an uploaded
///   file as HTML or script.
/// - X-Frame-Options: no other site can show our pages in a frame (protects against clickjacking).
/// - Referrer-Policy: addresses with record ids are not sent to other sites.
/// A header that is already set is not overwritten.
/// </summary>
public class SecurityHeadersMiddleware(RequestDelegate next)
{
    public static readonly IReadOnlyDictionary<string, string> Headers = new Dictionary<string, string>
    {
        ["X-Content-Type-Options"] = "nosniff",
        ["X-Frame-Options"] = "DENY",
        ["Referrer-Policy"] = "strict-origin-when-cross-origin"
    };

    public Task InvokeAsync(HttpContext context)
    {
        foreach (var (name, value) in Headers)
            context.Response.Headers.TryAdd(name, value);

        return next(context);
    }
}
