using System.ComponentModel;
using NetForge.Server.Platform.Authorization;

namespace NetForge.Server.Features.Users;

// Accounts are the platform's, not one tenant's: a tenant manages its members from its own page.
[HostPermission]
public static class UserPermissions
{
    [Description("View users")]
    public const string Read = "users.read";

    [Description("Create users and send invitations")]
    public const string Create = "users.create";

    [Description("Edit users: roles, lock state, email verification, password resets")]
    public const string Update = "users.update";

    [Description("Delete users")]
    public const string Delete = "users.delete";
}
