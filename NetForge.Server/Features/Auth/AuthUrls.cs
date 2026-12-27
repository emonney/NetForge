using Microsoft.AspNetCore.Http.HttpResults;
using NetForge.Server.Platform;
using NetForge.Server.Platform.Errors;

namespace NetForge.Server.Features.Auth;

internal static class AuthUrls
{
    /// <summary>SPA origin for redirecting the visitor whose request this is: configured App:ClientUrl, else the
    /// request origin (correct where SPA + API share an origin). For a link in an email: <see cref="EmailBaseUrl"/>.</summary>
    public static string ClientBaseUrl(HttpContext http, AppOptions options) =>
        string.IsNullOrWhiteSpace(options.ClientUrl) ? RequestOrigin(http) : options.ClientUrl.TrimEnd('/');

    /// <summary>The address this request came to. Only for sending the same visitor back to where they are.</summary>
    public static string RequestOrigin(HttpContext http) => $"{http.Request.Scheme}://{http.Request.Host}";

    /// <summary>
    /// The address links in an email start with: App:ClientUrl, else the request's own where
    /// <see cref="CanLinkFromEmails"/> says that is this app's. Throws <see cref="AppAddressMissingException"/> when
    /// there is none, so call it first in a handler: then nothing is looked up, changed or half done.
    /// </summary>
    public static string EmailBaseUrl(HttpContext http, AppOptions options) =>
        TryEmailBaseUrl(http, options) ?? throw new AppAddressMissingException();

    /// <summary><see cref="EmailBaseUrl"/> for a handler that answers with a redirect: null instead of an error.</summary>
    public static string? TryEmailBaseUrl(HttpContext http, AppOptions options)
    {
        var services = http.RequestServices;
        if (CanLinkFromEmails(options, services.GetRequiredService<IConfiguration>(), services.GetRequiredService<IHostEnvironment>()))
            return ClientBaseUrl(http, options);

        services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(AuthUrls)).LogError(
            "An email with a link was not sent, because App:ClientUrl is not set. Set it to this app's public address, e.g. https://app.example.com.");
        return null;
    }

    /// <summary>Whether this app knows its own address: it is configured, or a request can only arrive on it, because
    /// AllowedHosts names the hosts. In Development any address will do.</summary>
    public static bool CanLinkFromEmails(AppOptions options, IConfiguration configuration, IHostEnvironment environment)
    {
        if (!string.IsNullOrWhiteSpace(options.ClientUrl) || environment.IsDevelopment()) return true;

        // The entries that make the host filter let everything through.
        var hosts = (configuration["AllowedHosts"] ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return hosts.Length > 0 && !hosts.Any(host => host is "*" or "[::]" or "0.0.0.0");
    }

    /// <summary>Only allow local relative paths as a post-login redirect — blocks open redirects.</summary>
    public static string SafeReturnPath(string? returnUrl) => AppPath(returnUrl) ?? "/";

    /// <summary>The value if it is a path in this app ("/orders/12"), else null. An address with a host isn't one.</summary>
    public static string? AppPath(string? url) =>
        url is ['/', ..] && RedirectHttpResult.IsLocalUrl(url) ? url : null;
}
