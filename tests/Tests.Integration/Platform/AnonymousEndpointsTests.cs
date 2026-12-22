using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Platform;

/// <summary>
/// Every <c>/api</c> endpoint that runs without authorization has been looked at by a person.
/// <para>
/// An anonymous request still gets a tenant — whatever its host/path/header names, else the default — and
/// the EF tenant filter scopes every query to it. That is right for branding (a sign-in page has to show
/// <em>someone's</em> logo) and a leak for anything else: an anonymous endpoint that reads a tenant-scoped
/// table publishes that table, and real products have shipped exactly that. So a new public
/// endpoint fails this test until it is added below, with what it reads — and if the answer is
/// tenant-scoped data, it should take its tenant explicitly (route or host) rather than ambiently.
/// </para>
/// Trimmed editions have fewer endpoints; entries for features they don't have are simply unused.
/// </summary>
[Collection(IntegrationCollection.Name)]
public sealed class AnonymousEndpointsTests(CustomWebApplicationFactory factory)
{
    private static readonly HashSet<string> Reviewed = new(StringComparer.OrdinalIgnoreCase)
    {
        // Branding: app-level settings and the resolved tenant's colour — public by design.
        "GET /api/appearance/",

        // Credentials and account recovery. These read and write AspNetUsers, which is not tenant-scoped,
        // behind the Auth rate limit. Register and OAuth sign-up grant Account.DefaultRole in the *default*
        // tenant — never the tenant the request resolved to (the hostname's, under Host/Subdomain), unless that
        // tenant's own joining rules admit the account, and then only once its email is confirmed (TenantSelfJoin).
        "POST /api/auth/login",
        "POST /api/auth/login/2fa",
        "POST /api/auth/login/recovery-code",
        "POST /api/auth/logout",
        "POST /api/auth/register",
        "POST /api/auth/confirm-email",
        "POST /api/auth/resend-confirmation",
        "POST /api/auth/forgot-password",
        "POST /api/auth/reset-password",
        "GET /api/auth/public-config",
        "GET /api/auth/external/providers",
        "GET /api/auth/external/{provider}/challenge",
        "GET /api/auth/external/callback",

    };

    [Fact]
    public void Every_anonymous_api_endpoint_has_been_reviewed()
    {
        var unreviewed = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(IsApi)
            .Where(IsAnonymous)
            .Select(Describe)
            .Where(endpoint => !Reviewed.Contains(endpoint))
            .Distinct()
            .Order()
            .ToList();

        unreviewed.ShouldBeEmpty(
            "These endpoints run without authorization and aren't in the reviewed list. Check what each " +
            "reads: if it is tenant-scoped data, make the endpoint name its tenant explicitly.");
    }

    private static bool IsApi(RouteEndpoint endpoint) =>
        Path(endpoint).StartsWith("/api/", StringComparison.OrdinalIgnoreCase);

    // No fallback authorization policy is configured, so an endpoint without [Authorize] data is open.
    private static bool IsAnonymous(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
        || endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Count == 0;

    private static string Describe(RouteEndpoint endpoint)
    {
        var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["*"];
        return $"{string.Join(",", methods)} {Path(endpoint)}";
    }

    private static string Path(RouteEndpoint endpoint) => "/" + (endpoint.RoutePattern.RawText ?? "").TrimStart('/');
}
