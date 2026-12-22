using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetForge.Server.Platform.MultiTenancy;

public enum TenantStatus
{
    Active,
    Suspended,
}

/// <summary>
/// A tenant (organisation) in the system. The <see cref="Id"/> <em>is</em> the string TenantId carried
/// by every <see cref="ITenantScoped"/> row and by the resolution strategies — for subdomain resolution
/// it doubles as the subdomain label (e.g. <c>acme</c> → <c>acme.app.com</c>). The platform default
/// tenant (<see cref="TenancyOptions.DefaultTenant"/>) always exists; single-tenant mode only ever uses it.
/// </summary>
public sealed class Tenant
{
    /// <summary>Stable slug, lowercased; the TenantId and (for subdomain resolution) the subdomain label.</summary>
    public required string Id { get; set; }

    public required string Name { get; set; }

    public TenantStatus Status { get; set; } = TenantStatus.Active;

    /// <summary>Brand colour applied as the primary CSS variable when this tenant is active (hex or oklch).</summary>
    public string? PrimaryColor { get; set; }

    public string? LogoUrl { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    // --- Joining by signing up on this tenant's own address (see TenantSelfJoin). Both rules off is the
    //     default: invitation only. An invitation picks its own role and is unaffected by either rule. ---

    /// <summary>Email domains whose owners may join, normalised and comma-separated ("ucc.edu.gh,staff.ucc.edu.gh");
    /// null = the rule is off. Matched exactly against the part after "@" of a <em>confirmed</em> address.</summary>
    public string? SelfJoinDomains { get; set; }

    /// <summary>Role a domain joiner gets; null = the app's <c>Account.DefaultRole</c>.</summary>
    public string? SelfJoinDomainsRoleId { get; set; }

    /// <summary>Whether anyone may join — for a community or public workspace. Pair it with a narrow role.</summary>
    public bool SelfJoinOpen { get; set; }

    /// <summary>Role an open joiner gets; null = the app's <c>Account.DefaultRole</c>.</summary>
    public string? SelfJoinOpenRoleId { get; set; }

    public bool AcceptsSelfJoin => Status == TenantStatus.Active && (SelfJoinOpen || !string.IsNullOrEmpty(SelfJoinDomains));
}

internal sealed class TenantConfig : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("Tenants");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasMaxLength(64);
        builder.Property(x => x.Name).HasMaxLength(128).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.PrimaryColor).HasMaxLength(32);
        builder.Property(x => x.LogoUrl).HasMaxLength(2048);
        builder.Property(x => x.SelfJoinDomains).HasMaxLength(512);
        builder.Property(x => x.SelfJoinDomainsRoleId).HasMaxLength(450);
        builder.Property(x => x.SelfJoinOpenRoleId).HasMaxLength(450);
        builder.Ignore(x => x.AcceptsSelfJoin);

        // The platform default tenant always exists — every user/row references it, and single-tenant
        // mode only ever uses it. Seeded via the model so it's present after migration in prod too,
        // not only under the dev seeders. Fixed CreatedAt keeps the migration deterministic.
        // Named after the product (not "Default"): the shell white-labels from the active tenant, so this
        // row *is* the product identity — renaming it (or giving it a logo) rebrands the app's own header.
        builder.HasData(new Tenant
        {
            Id = TenancyOptions.DefaultTenant,
            Name = "NetForge",
            Status = TenantStatus.Active,
            CreatedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
        });
    }
}
