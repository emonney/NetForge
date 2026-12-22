using System.Reflection;
using NetForge.Server.Features.Appearance;
using NetForge.Server.Features.Health;
using NetForge.Server.Features.Roles;
using NetForge.Server.Features.Settings;
using NetForge.Server.Features.Users;
using NetForge.Server.Platform.Authorization;
using Shouldly;

namespace NetForge.Tests.Unit.Platform;

/// <summary>
/// The catalog is reflected once at startup from every <c>*Permissions</c> class's <c>public const
/// string</c> fields. These tests pin the discovery (a real slice permission shows up, with its
/// <c>[Description]</c> and derived group), the wildcard-aware <see cref="PermissionCatalog.IsAssignable"/>
/// that role assignment validates against, and what a grant amounts to in a tenant other than the host's.
/// </summary>
public class PermissionCatalogTests
{
    // Reflect the real server assembly — the same one the app uses at startup. Anchored on a core
    // (non-demo) slice's permission so this fact holds whether or not the Sales demo is included.
    private static readonly PermissionCatalog Catalog = new(typeof(UserPermissions).Assembly);

    [Fact]
    public void Discovers_slice_permission_constants_with_description_and_group()
    {
        var matches = Catalog.All.Where(c => c.Name == "users.read").ToList();

        matches.Count.ShouldBe(1); // discovered exactly once, however many endpoints reference it
        matches[0].Group.ShouldBe("users");          // prefix before the first dot
        matches[0].Description.ShouldBe("View users"); // from the [Description] attribute
    }

    [Fact]
    public void Excludes_underscore_prefixed_template_namespaces()
    {
        // Features/_Template constants must never leak into the live catalog.
        Catalog.All.ShouldNotContain(c => c.Name.StartsWith("template.", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("users.read")]      // exact declared permission
    [InlineData("users.*")]          // wildcard over a known group
    [InlineData("*")]                // superadmin
    public void IsAssignable_accepts_declared_permissions_and_known_wildcards(string permission) =>
        Catalog.IsAssignable(permission).ShouldBeTrue();

    [Theory]
    [InlineData("users.fly")]        // undeclared action
    [InlineData("nonsense.*")]       // wildcard over an unknown group
    [InlineData("totally.made.up")]  // undeclared permission
    public void IsAssignable_rejects_unknown_permissions(string permission) =>
        Catalog.IsAssignable(permission).ShouldBeFalse();

    [Fact]
    public void Platform_wide_permissions_are_host_permissions_and_tenant_data_ones_are_not()
    {
        HostOnly(UserPermissions.Read).ShouldBeTrue();      // accounts are the platform's
        HostOnly(RolePermissions.Update).ShouldBeTrue();    // role definitions are shared by every tenant
        HostOnly(SettingPermissions.Update).ShouldBeTrue(); // app-scoped settings
        HostOnly(HealthPermissions.Read).ShouldBeTrue();
        HostOnly(AppearancePermissions.Manage).ShouldBeFalse(); // saved per tenant
    }

    [Fact]
    public void In_a_tenant_the_superadmin_wildcard_grants_every_tenant_level_permission_by_name_and_nothing_else()
    {
        var granted = Catalog.InTenant([PermissionClaims.All]);

        granted.ShouldBe(Catalog.All.Where(p => !p.HostOnly).Select(p => p.Name), ignoreOrder: true);
        granted.ShouldContain(AppearancePermissions.Manage);
        granted.ShouldNotContain(PermissionClaims.All);
        granted.ShouldNotContain(UserPermissions.Read);
        granted.ShouldNotContain(RolePermissions.Update);
    }

    [Fact]
    public void In_a_tenant_a_host_permission_is_dropped_however_it_was_granted()
    {
        Catalog.InTenant(["users.*", RolePermissions.Read]).ShouldBeEmpty();
        Catalog.InTenant([AppearancePermissions.Manage, SettingPermissions.Update]).ShouldBe([AppearancePermissions.Manage]);
    }

    private static bool HostOnly(string permission) => Catalog.All.Single(p => p.Name == permission).HostOnly;
}
