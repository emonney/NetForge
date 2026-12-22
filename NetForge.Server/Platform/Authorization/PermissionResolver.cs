using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using NetForge.Server.Platform.MultiTenancy;

namespace NetForge.Server.Platform.Authorization;

/// <summary>
/// The one place a user's roles in a tenant become permissions: the union of those roles' permission claims,
/// narrowed by <see cref="PermissionCatalog.InTenant"/> outside the host's tenant. The claims factory projects
/// the principal through it, and so does the sign-in response, which builds the SPA identity before that
/// principal is reissued — two copies of the rule would let the UI and the API disagree about what a tenant's
/// admin can do.
/// </summary>
public sealed class PermissionResolver(
    RoleManager<IdentityRole> roles, PermissionCatalog catalog, IOptions<TenancyOptions> tenancy)
{
    public async Task<string[]> ForRolesAsync(IEnumerable<string> roleNames, string tenantId)
    {
        var permissions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var roleName in roleNames)
        {
            var role = await roles.FindByNameAsync(roleName);
            if (role is null) continue;

            foreach (var claim in await roles.GetClaimsAsync(role))
                if (claim.Type == PermissionClaims.ClaimType)
                    permissions.Add(claim.Value);
        }

        return tenancy.Value.IsHostTenant(tenantId) ? permissions.ToArray() : catalog.InTenant(permissions).ToArray();
    }
}
