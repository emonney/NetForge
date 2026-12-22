using Microsoft.Extensions.Options;

namespace NetForge.Server.Platform.MultiTenancy;

public enum TenancyMode
{
    SingleTenant,
    MultiTenant,
}

/// <summary>Bound from the "Tenancy" config section. SingleTenant by default — the tenant UI stays invisible.</summary>
public sealed class TenancyOptions
{
    public const string DefaultTenant = "default";

    public TenancyMode Mode { get; set; } = TenancyMode.SingleTenant;

    /// <summary>
    /// How a multi-tenant request names its tenant — one of <see cref="TenantResolution"/>. <c>UserClaim</c>
    /// by default: it is right for every deployment served from a single hostname, which is most of them.
    /// The others are for a hostname or URL per tenant. Whichever is set, a request can only name a tenant
    /// that exists, and a signed-in principal's claim stays authoritative. Validated at startup, so a
    /// misspelling fails the boot instead of quietly degrading.
    /// </summary>
    public string Resolution { get; set; } = TenantResolution.UserClaim;

    /// <summary>
    /// Hostname → tenant id, for customers on their own domain (<c>"portal.acme.com": "acme"</c>). Read by
    /// <c>Host</c> resolution and tried first by <c>Subdomain</c>. Matched case-insensitively with any
    /// trailing dot ignored; the port is never part of it.
    /// </summary>
    public Dictionary<string, string> HostMap { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    internal static string NormalizeHost(string host) => host.Trim().TrimEnd('.').ToLowerInvariant();

    /// <summary>
    /// True for the tenant host administration happens in: the default one, or any tenant in single-tenant
    /// mode. Only there do <c>[HostPermission]</c> permissions apply.
    /// </summary>
    public bool IsHostTenant(string tenantId) =>
        Mode != TenancyMode.MultiTenant || string.Equals(tenantId, DefaultTenant, StringComparison.OrdinalIgnoreCase);
}

/// <summary>The strategies <see cref="TenancyOptions.Resolution"/> accepts.</summary>
public static class TenantResolution
{
    /// <summary>The signed-in user's tenant claim. Nothing in the request names a tenant.</summary>
    public const string UserClaim = "UserClaim";

    /// <summary>The whole hostname, looked up in <see cref="TenancyOptions.HostMap"/>. Never parsed.</summary>
    public const string Host = "Host";

    /// <summary>A mapped host first, then the first label of <c>acme.app.com</c> — but only when that label
    /// is a tenant's id. Labels <c>www</c> and <c>app</c> are never read as one.</summary>
    public const string Subdomain = "Subdomain";

    /// <summary>The first path segment (<c>/acme/…</c>; never <c>/api</c>), when it is a tenant's id.</summary>
    public const string Path = "Path";

    /// <summary>The <c>X-Tenant-Id</c> header, when it is a tenant's id.</summary>
    public const string Header = "Header";

    public static readonly IReadOnlyList<string> All = [UserClaim, Host, Subdomain, Path, Header];

    /// <summary>The canonical spelling of <paramref name="value"/>, or null when it names no strategy.</summary>
    public static string? Canonical(string? value) =>
        All.FirstOrDefault(s => string.Equals(s, value?.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Refuses, at boot, a tenancy config that could only misbehave quietly. A misspelt strategy used to fall
/// through to UserClaim, which takes every tenant's branding off its sign-in page with nothing logged;
/// <c>Host</c> with an empty map can only ever resolve the default tenant.
/// </summary>
internal sealed class TenancyOptionsValidator : IValidateOptions<TenancyOptions>
{
    public ValidateOptionsResult Validate(string? name, TenancyOptions options)
    {
        var resolution = TenantResolution.Canonical(options.Resolution);
        if (resolution is null)
            return ValidateOptionsResult.Fail(
                $"Tenancy:Resolution '{options.Resolution}' is not a resolution strategy. " +
                $"Use one of: {string.Join(", ", TenantResolution.All)}.");

        var failures = new List<string>();
        if (options.Mode == TenancyMode.MultiTenant && resolution == TenantResolution.Host && options.HostMap.Count == 0)
            failures.Add(
                "Tenancy:Resolution is 'Host' but Tenancy:HostMap is empty, so every request would resolve to the " +
                "default tenant. Map each hostname to its tenant id, or use 'UserClaim'.");
        foreach (var (host, tenant) in options.HostMap)
            if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(tenant))
                failures.Add($"Tenancy:HostMap entry '{host}' → '{tenant}' needs both a hostname and a tenant id.");

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

/// <summary>
/// Marker for tenant-owned entities. The DbContext adds a global query filter
/// (WHERE TenantId = current) to every entity implementing this.
/// <para>
/// <b>Leave <see cref="TenantId"/> unset</b> (empty) on new rows — <see cref="TenantInterceptor"/> stamps
/// the active tenant, and only skips rows that already carry one so a seeder can write cross-tenant data.
/// A property initializer therefore reads as "already stamped": defaulting it to <c>DefaultTenant</c>
/// silently writes <em>every</em> row of that entity into the default tenant, where the query filter can
/// never see it again.
/// </para>
/// </summary>
public interface ITenantScoped
{
    string TenantId { get; set; }
}
