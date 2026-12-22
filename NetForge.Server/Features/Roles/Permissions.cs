using System.ComponentModel;
using NetForge.Server.Platform.Authorization;

namespace NetForge.Server.Features.Roles;

// Role definitions are shared by every tenant; only their assignment is per-tenant.
[HostPermission]
public static class RolePermissions
{
    [Description("View roles and the permission catalog")]
    public const string Read = "roles.read";

    [Description("Create roles")]
    public const string Create = "roles.create";

    [Description("Edit roles and assign permissions")]
    public const string Update = "roles.update";

    [Description("Delete roles")]
    public const string Delete = "roles.delete";
}
