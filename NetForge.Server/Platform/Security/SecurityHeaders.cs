namespace NetForge.Server.Platform.Security;

public static class SecurityHeaders
{
    // Limits only what no screen of the app does, so it can stay on for everyone. A policy that also lists where
    // scripts, styles and images may come from is stronger, but has to fit the app: see the security page of the docs.
    private const string ContentPolicy = "object-src 'none'; base-uri 'self'; frame-ancestors 'self'";

    /// <summary>
    /// Sends the browser's protective headers with every response. One that an endpoint has set itself stays, so a
    /// download can be stricter and a page meant for other sites' frames can be more open.
    /// </summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) => app.Use((http, next) =>
    {
        // At the last moment, because the exception handler clears what was set before it.
        http.Response.OnStarting(() =>
        {
            var headers = http.Response.Headers;
            headers.TryAdd("X-Content-Type-Options", "nosniff");
            headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");
            headers.TryAdd("Content-Security-Policy", ContentPolicy);
            return Task.CompletedTask;
        });
        return next(http);
    });
}
