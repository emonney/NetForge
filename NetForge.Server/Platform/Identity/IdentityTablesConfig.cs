using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NetForge.Server.Platform.Auditing;

namespace NetForge.Server.Platform.Identity;

/// <summary>
/// Redacts the user tokens Identity stores — authenticator keys, recovery codes, and any OAuth token a provider
/// saves — from audit logs. As with <see cref="AppUserConfig"/>, the column is Identity's, so an attribute can't.
/// </summary>
internal sealed class UserTokenConfig : IEntityTypeConfiguration<IdentityUserToken<string>>
{
    public void Configure(EntityTypeBuilder<IdentityUserToken<string>> builder) =>
        builder.Property(x => x.Value).MarkSensitive();
}

/// <summary>Redacts the external account's id. It is half of the table's key, so it would show in the audit entry's
/// entity id rather than among its changes.</summary>
internal sealed class UserLoginConfig : IEntityTypeConfiguration<IdentityUserLogin<string>>
{
    public void Configure(EntityTypeBuilder<IdentityUserLogin<string>> builder) =>
        builder.Property(x => x.ProviderKey).MarkSensitive();
}
