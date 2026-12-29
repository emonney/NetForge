using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NetForge.Server.Data;
using NetForge.Server.Features.Auth;
using NetForge.Server.Features.Roles;
using NetForge.Server.Features.Settings;
using NetForge.Server.Features.Users;
using NetForge.Server.Platform.Authorization;
using NetForge.Server.Platform.MultiTenancy;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Features.Roles;

/// <summary>
/// Nobody hands out more than they have, on any of the screens where a role or a permission is given: the user list,
/// the role editor and the default-role setting. (The tenant screens are in <c>TenantAdminScopeTests</c>.)
/// </summary>
[Collection(IntegrationCollection.Name)]
public sealed class GrantGuardTests(CustomWebApplicationFactory factory)
{
    private static readonly string[] UserAdmin = [UserPermissions.Read, UserPermissions.Create, UserPermissions.Update];
    private static readonly string[] RoleAdmin = [RolePermissions.Read, RolePermissions.Create, RolePermissions.Update];

    [Fact]
    public async Task A_role_with_more_rights_than_yours_cant_be_given()
    {
        var user = await CreateUserAsync();
        var client = factory.CreateAuthenticatedClient(permissions: UserAdmin);

        await ShouldRefuseAsync(await SetRolesAsync(client, user, SystemRoles.Admin), "all permissions");
        await ShouldRefuseAsync(await client.PostAsJsonAsync("/api/users", NewUser(SystemRoles.Admin)), "all permissions");
        (await RolesOfAsync(user)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_role_that_does_no_more_than_you_can_be_given()
    {
        var role = await CreateRoleAsync(UserPermissions.Read);
        var user = await CreateUserAsync();
        var client = factory.CreateAuthenticatedClient(permissions: UserAdmin);

        (await SetRolesAsync(client, user, role)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.PostAsJsonAsync("/api/users", NewUser(role))).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await RolesOfAsync(user)).ShouldBe([role]);
    }

    [Fact]
    public async Task A_role_somebody_else_gave_stays_and_can_be_taken_away()
    {
        var small = await CreateRoleAsync(UserPermissions.Read);
        var user = await CreateUserAsync(SystemRoles.Admin);
        var client = factory.CreateAuthenticatedClient(permissions: UserAdmin);

        (await SetRolesAsync(client, user, SystemRoles.Admin, small)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SetRolesAsync(client, user, small)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RolesOfAsync(user)).ShouldBe([small]);
        await ShouldRefuseAsync(await SetRolesAsync(client, user, SystemRoles.Admin), "all permissions");
    }

    [Fact]
    public async Task The_email_of_an_account_with_more_rights_cant_be_changed()
    {
        var admin = await CreateUserAsync(SystemRoles.Admin);
        var member = await CreateUserAsync(await CreateRoleAsync(UserPermissions.Read));
        var client = factory.CreateAuthenticatedClient(permissions: UserAdmin);

        (await client.PutAsJsonAsync($"/api/users/{admin}", new UpdateUserRequest("Renamed", NewEmail())))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await client.PutAsJsonAsync($"/api/users/{admin}", new UpdateUserRequest("Renamed", await EmailOfAsync(admin))))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.PutAsJsonAsync($"/api/users/{member}", new UpdateUserRequest(null, NewEmail())))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_permission_you_dont_have_cant_be_put_in_a_role()
    {
        var client = factory.CreateAuthenticatedClient(permissions: [.. RoleAdmin, UserPermissions.Read]);

        await ShouldRefuseAsync(await client.PostAsJsonAsync("/api/roles", new SaveRoleRequest(NewName(), ["*"])), "all permissions");
        await ShouldRefuseAsync(
            await client.PostAsJsonAsync("/api/roles", new SaveRoleRequest(NewName(), [UserPermissions.Read, UserPermissions.Delete])),
            UserPermissions.Delete);

        var created = await client.PostAsJsonAsync("/api/roles", new SaveRoleRequest(NewName(), [UserPermissions.Read]));
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var role = (await created.Content.ReadFromJsonAsync<RoleDto>())!;
        role.CanGive.ShouldBeTrue();
        await ShouldRefuseAsync(
            await client.PutAsJsonAsync($"/api/roles/{role.Id}", new SaveRoleRequest(role.Name, [UserPermissions.Read, UserPermissions.Delete])),
            UserPermissions.Delete);
    }

    [Fact]
    public async Task Editing_a_role_keeps_the_permissions_it_already_has()
    {
        // The editor saves a wildcard as the permissions it stands for, and that isn't giving anything new either.
        var name = await CreateRoleAsync("settings.*", UserPermissions.Delete);
        var client = factory.CreateAuthenticatedClient(permissions: RoleAdmin);
        var role = (await client.GetFromJsonAsync<List<RoleDto>>("/api/roles"))!.Single(r => r.Name == name);
        role.CanGive.ShouldBeFalse();

        var saved = await client.PutAsJsonAsync($"/api/roles/{role.Id}",
            new SaveRoleRequest(name, [SettingPermissions.Read, UserPermissions.Delete, RolePermissions.Read]));
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await saved.Content.ReadFromJsonAsync<RoleDto>())!.Permissions
            .ShouldBe([RolePermissions.Read, SettingPermissions.Read, UserPermissions.Delete], ignoreOrder: true);
    }

    [Fact]
    public async Task The_default_role_is_one_you_could_give_and_from_then_on_anyone_can()
    {
        var name = await CreateRoleAsync(UserPermissions.Delete);
        var limited = factory.CreateAuthenticatedClient(permissions: [SettingPermissions.Read, SettingPermissions.Update]);
        await ShouldRefuseAsync(await SetDefaultRoleAsync(limited, name), UserPermissions.Delete);

        var admin = factory.CreateAuthenticatedClient(permissions: PermissionClaims.All);
        (await SetDefaultRoleAsync(admin, name)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        try
        {
            var user = await CreateUserAsync();
            (await SetRolesAsync(factory.CreateAuthenticatedClient(permissions: UserAdmin), user, name))
                .StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        finally
        {
            (await SetDefaultRoleAsync(admin, SystemRoles.Member)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }
    }

    [Fact]
    public async Task A_role_cant_take_the_default_roles_name_with_more_rights_than_yours()
    {
        var existing = await CreateRoleAsync(UserPermissions.Delete);
        var vacant = NewName();
        var admin = factory.CreateAuthenticatedClient(permissions: PermissionClaims.All);
        // The setting holds a name, so it can point at a role that isn't there: one changed past the role screen.
        var standIn = await CreateRoleAsync();
        await RenameRoleAsync(standIn, vacant);
        (await SetDefaultRoleAsync(admin, vacant)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await RenameRoleAsync(vacant, standIn);
        try
        {
            var client = factory.CreateAuthenticatedClient(permissions: RoleAdmin);
            var role = (await client.GetFromJsonAsync<List<RoleDto>>("/api/roles"))!.Single(r => r.Name == existing);
            await ShouldRefuseAsync(
                await client.PutAsJsonAsync($"/api/roles/{role.Id}", new SaveRoleRequest(vacant, [UserPermissions.Delete])),
                UserPermissions.Delete);
            (await client.PutAsJsonAsync($"/api/roles/{role.Id}", new SaveRoleRequest(NewName(), [UserPermissions.Delete])))
                .StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        finally
        {
            (await SetDefaultRoleAsync(admin, SystemRoles.Member)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }
    }

    /// <summary>Otherwise new accounts would get no role from then on, and nobody would be told.</summary>
    [Fact]
    public async Task The_default_role_can_be_renamed_and_stays_the_default_and_cant_be_deleted()
    {
        var name = await CreateRoleAsync(UserPermissions.Read);
        var admin = factory.CreateAuthenticatedClient(permissions: PermissionClaims.All);
        var role = (await admin.GetFromJsonAsync<List<RoleDto>>("/api/roles"))!.Single(r => r.Name == name);
        (await SetDefaultRoleAsync(admin, name)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        try
        {
            var renamed = NewName();
            (await admin.PutAsJsonAsync($"/api/roles/{role.Id}", new SaveRoleRequest(renamed, [UserPermissions.Read])))
                .StatusCode.ShouldBe(HttpStatusCode.OK);
            (await admin.DeleteAsync($"/api/roles/{role.Id}")).StatusCode.ShouldBe(HttpStatusCode.Conflict);

            var created = await admin.PostAsJsonAsync("/api/users",
                new CreateUserRequest(NewEmail(), null, null, EmailConfirmed: true, SendInvite: false, CustomWebApplicationFactory.LoginPassword));
            (await created.Content.ReadFromJsonAsync<UserDto>())!.Roles.ShouldBe([renamed]);
        }
        finally
        {
            (await SetDefaultRoleAsync(admin, SystemRoles.Member)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }
        (await admin.DeleteAsync($"/api/roles/{role.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private static async Task ShouldRefuseAsync(HttpResponseMessage response, string naming)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await response.Content.ReadFromJsonAsync<ProblemResponse>())!.Detail.ShouldNotBeNull().ShouldContain(naming);
    }

    private static Task<HttpResponseMessage> SetRolesAsync(HttpClient client, string userId, params string[] roles) =>
        client.PutAsJsonAsync($"/api/users/{userId}/roles", new UpdateUserRolesRequest(roles));

    private static Task<HttpResponseMessage> SetDefaultRoleAsync(HttpClient client, string role) =>
        client.PutAsJsonAsync($"/api/settings/{AccountSettings.DefaultRole}", new { value = role });

    private static CreateUserRequest NewUser(string role) =>
        new(NewEmail(), null, [role], EmailConfirmed: true, SendInvite: false, CustomWebApplicationFactory.LoginPassword);

    private static string NewEmail() => $"grant-{Guid.NewGuid():N}@netforge.test";
    private static string NewName() => $"grant-{Guid.NewGuid():N}"[..20];

    private async Task<string> CreateRoleAsync(params string[] permissions)
    {
        using var scope = factory.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var role = new IdentityRole(NewName());
        (await roles.CreateAsync(role)).Succeeded.ShouldBeTrue();
        foreach (var permission in permissions)
            await roles.AddClaimAsync(role, new Claim(PermissionClaims.ClaimType, permission));
        return role.Name!;
    }

    private async Task RenameRoleAsync(string from, string to)
    {
        using var scope = factory.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var role = (await roles.FindByNameAsync(from))!;
        await roles.SetRoleNameAsync(role, to);
        (await roles.UpdateAsync(role)).Succeeded.ShouldBeTrue();
    }

    private async Task<string> CreateUserAsync(params string[] roleNames)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var email = NewEmail();
        var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
        (await users.CreateAsync(user)).Succeeded.ShouldBeTrue();
        foreach (var name in roleNames)
            await scope.ServiceProvider.GetRequiredService<ITenantRoleService>()
                .GrantRoleAsync(user.Id, TenancyOptions.DefaultTenant, (await roles.FindByNameAsync(name))!.Id);
        return user.Id;
    }

    private async Task<IReadOnlyList<string>> RolesOfAsync(string userId)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ITenantRoleService>().RoleNamesAsync(userId, TenancyOptions.DefaultTenant);
    }

    private async Task<string> EmailOfAsync(string userId)
    {
        using var scope = factory.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().FindByIdAsync(userId))!.Email!;
    }
}
