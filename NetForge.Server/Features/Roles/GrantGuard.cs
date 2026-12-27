using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using NetForge.Server.Data;
using NetForge.Server.Features.Auth;
using NetForge.Server.Platform.Authorization;
using NetForge.Server.Platform.Errors;
using NetForge.Server.Platform.Features;
using NetForge.Server.Platform.MultiTenancy;
using NetForge.Server.Platform.Settings;

namespace NetForge.Server.Features.Roles;

/// <summary>
/// Nobody hands out more than they have. A role or a permission can be given to somebody by whoever holds all of it
/// themselves; what the default role holds may be given by anyone, because every new account gets that. Ask this
/// wherever a role or a permission is assigned: otherwise the right to edit users is the right to be an administrator.
/// <para>Taking away needs no check, and neither does leaving in place what somebody else gave.</para>
/// </summary>
public sealed class GrantGuard(
    PermissionResolver permissions, ITenantRoleService tenantRoles, ISettingService settings, IHttpContextAccessor http)
{
    /// <summary>The caller gives these permissions to a role.</summary>
    public void EnsureCanGive(IEnumerable<string> given)
    {
        var own = Own;
        Refuse(given.Where(p => !PermissionClaims.Satisfies(own, p)));
    }

    /// <summary>The caller gives this role to somebody in the tenant.</summary>
    public async Task EnsureCanGiveAsync(IdentityRole role, string tenantId, CancellationToken ct = default) =>
        Refuse(await MissingAsync([role.Name!], tenantId, ct));

    /// <summary>
    /// The caller sets a user's roles in the tenant to these. Only the ones the user doesn't have yet are checked.
    /// </summary>
    public async Task EnsureCanGiveAsync(
        string userId, IEnumerable<IdentityRole> target, string tenantId, CancellationToken ct = default)
    {
        var held = await tenantRoles.RoleNamesAsync(userId, tenantId, ct);
        var added = target.Select(r => r.Name!).Except(held, StringComparer.OrdinalIgnoreCase).ToArray();
        Refuse(await MissingAsync(added, tenantId, ct));
    }

    /// <summary>Whether <see cref="EnsureCanGiveAsync(IdentityRole, string, CancellationToken)"/> would let it pass.</summary>
    public async Task<bool> CanGiveAsync(IdentityRole role, string tenantId, CancellationToken ct = default) =>
        (await MissingAsync([role.Name!], tenantId, ct)).Count == 0;

    /// <summary>
    /// The caller moves an account to another email address. Whoever reads mail there can set a password and sign in,
    /// so this gives away everything the account can do, in every tenant.
    /// </summary>
    public async Task EnsureCanHandOverAsync(AppUser user, CancellationToken ct = default)
    {
        var missing = new List<string>();
        foreach (var tenantId in await tenantRoles.TenantIdsForUserAsync(user.Id, ct))
            missing.AddRange(await MissingAsync(await tenantRoles.RoleNamesAsync(user.Id, tenantId, ct), tenantId, ct));
        if (missing.Count > 0)
            throw new ForbiddenException("This account can do more than yours, so you can't change its email address. Ask an administrator.");
    }

    /// <summary>Whether new accounts get the role with this name.</summary>
    public async Task<bool> IsDefaultRoleAsync(string roleName, CancellationToken ct = default) =>
        string.Equals(await settings.GetAsync<string>(AccountSettings.DefaultRole, ct), roleName, StringComparison.OrdinalIgnoreCase);

    private string[] Own =>
        http.HttpContext?.User.FindAll(PermissionClaims.ClaimType).Select(c => c.Value).ToArray() ?? [];

    private async Task<IReadOnlyList<string>> MissingAsync(IReadOnlyCollection<string> roleNames, string tenantId, CancellationToken ct)
    {
        if (roleNames.Count == 0) return [];
        var given = await permissions.ForRolesAsync(roleNames, tenantId); // what the roles amount to in that tenant
        var may = Own.ToList();
        if (await settings.GetAsync<string>(AccountSettings.DefaultRole, ct) is { Length: > 0 } defaultRole)
            may.AddRange(await permissions.ForRolesAsync([defaultRole], tenantId));
        return given.Where(p => !PermissionClaims.Satisfies(may, p)).ToArray();
    }

    private static void Refuse(IEnumerable<string> missing)
    {
        var names = missing.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToArray();
        if (names.Length == 0) return;

        var list = names.Contains(PermissionClaims.All)
            ? "all permissions"
            : string.Join(", ", names.Take(3)) + (names.Length > 3 ? $" and {names.Length - 3} more" : "");
        throw new ForbiddenException($"You can only give permissions you have yourself. You don't have: {list}.");
    }
}

public static class RoleLookup
{
    /// <summary>The roles with these names, once each. A name that isn't a role is the caller's mistake (400).</summary>
    public static async Task<List<IdentityRole>> FindAllByNameAsync(this RoleManager<IdentityRole> roles, IEnumerable<string> names)
    {
        var found = new List<IdentityRole>();
        foreach (var name in names.Distinct(StringComparer.OrdinalIgnoreCase))
            found.Add(await roles.FindByNameAsync(name) ?? throw new BadRequestException($"Role '{name}' does not exist."));
        return found;
    }
}

/// <summary>Registers <see cref="GrantGuard"/> (discovered via reflection at startup).</summary>
public sealed class GrantGuardRegistrar : IServiceRegistrar
{
    public void Register(IServiceCollection services) => services.AddScoped<GrantGuard>();
}
