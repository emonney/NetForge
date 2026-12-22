namespace NetForge.Server.Platform.Authorization;

/// <summary>
/// Marks a permission (one constant, or every constant of a <c>*Permissions</c> class) as acting on the whole
/// platform rather than on one tenant's data: accounts, role definitions, app-wide settings, infrastructure.
/// In multi-tenant mode such a permission takes effect only in the default tenant, where host administration
/// happens; in any other tenant it is dropped from the principal, and <c>*</c> or <c>group.*</c> grants only
/// the tenant-level permissions it covers. So <c>Admin</c> held in a customer's tenant is that tenant's admin,
/// not the platform's. Single-tenant apps never see the difference.
/// <para>
/// Leave it off a permission over tenant-scoped data — the default, and right for nearly every slice.
/// </para>
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Field)]
public sealed class HostPermissionAttribute : Attribute;
