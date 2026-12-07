namespace HrmsH.Api.Middlewares;

/// <summary>
/// Adds defensive HTTP headers to every API response: no MIME sniffing, no framing,
/// no referrer leakage, no caching of patient data, and a locked-down CSP for JSON responses.
/// </summary>
public sealed class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;

    public SecurityHeadersMiddleware(RequestDelegate next) => _next = next;

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = "camera=(self), microphone=(), geolocation=()";

            var path = context.Request.Path;
            if (path.StartsWithSegments("/api"))
            {
                // API responses carry patient data: never cache them and never render them as a page.
                headers["Cache-Control"] = "no-store";
                headers["Pragma"] = "no-cache";
                if (!headers.ContainsKey("Content-Security-Policy"))
                {
                    headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
                }
            }

            return Task.CompletedTask;
        });

        return _next(context);
    }
}
