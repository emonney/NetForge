using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

namespace NetForge.Server.Platform.Security;

/// <summary>
/// Behind a proxy, the visitor's address and scheme arrive in X-Forwarded-For and X-Forwarded-Proto. Anybody can send
/// those headers, and rate limits, sessions and the audit log rely on the address, so they count only when they come
/// from a proxy named in <see cref="AppOptions.TrustedProxies"/>, or from this machine.
/// </summary>
public static class TrustedProxies
{
    public static IServiceCollection AddTrustedProxies(this IServiceCollection services)
    {
        services.AddOptions<ForwardedHeadersOptions>().Configure<IOptions<AppOptions>>((options, app) =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

            var entries = (app.Value.TrustedProxies ?? "")
                .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var entry in entries)
            {
                if (IPAddress.TryParse(entry, out var address)) options.KnownProxies.Add(address);
                else if (System.Net.IPNetwork.TryParse(entry, out var network)) options.KnownIPNetworks.Add(network);
                else throw new InvalidOperationException(
                    $"App:TrustedProxies has '{entry}', which is neither an address (10.0.0.5) nor a network (10.0.0.0/8).");
            }

            // Follow the chain back for as long as each hop is a trusted proxy; the first that isn't is the visitor.
            if (entries.Length > 0) options.ForwardLimit = null;
        });
        return services;
    }

    public static void UseTrustedProxies(this WebApplication app)
    {
        // With ASPNETCORE_FORWARDEDHEADERS_ENABLED the framework has added this middleware itself. A second one would
        // go one step further back and take an address the visitor made up.
        if (!string.Equals(app.Configuration["ForwardedHeaders_Enabled"], "true", StringComparison.OrdinalIgnoreCase))
            app.UseForwardedHeaders();
    }
}
