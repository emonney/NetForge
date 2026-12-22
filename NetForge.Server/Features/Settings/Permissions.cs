using System.ComponentModel;
using NetForge.Server.Platform.Authorization;

namespace NetForge.Server.Features.Settings;

// App-scoped settings apply to every tenant.
[HostPermission]
public static class SettingPermissions
{
    [Description("View application settings")]
    public const string Read = "settings.read";

    [Description("Change application settings")]
    public const string Update = "settings.update";
}
