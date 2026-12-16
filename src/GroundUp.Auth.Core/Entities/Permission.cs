using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Entities;

namespace GroundUp.Auth.Core.Entities;

/// <summary>
/// Represents a granular, module-scoped authorization permission definition (e.g., "settings.read").
/// Permissions are seeded programmatically by modules and assigned to policies via <see cref="PolicyPermission"/>.
/// </summary>
public sealed class Permission : BaseEntity
{
    /// <summary>
    /// The unique dot-notation key identifying this permission (e.g., "settings.read").
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// The display name of the permission.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Optional description of what this permission grants.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// The module this permission belongs to (e.g., "settings", "users").
    /// </summary>
    public string Module { get; set; } = string.Empty;

    /// <summary>
    /// The resource the key names: the middle segment of <c>auth.members.read</c> (<c>members</c>), or the
    /// module for a two-part key such as <c>settings.read</c> (GU-118). Filled from the definition on startup.
    /// </summary>
    public string Resource { get; set; } = string.Empty;

    /// <summary>
    /// The permission's access level, for the policy editor to group by (GU-118). The permission check
    /// never reads it. Filled from the definition on startup.
    /// </summary>
    public PermissionAccessLevel AccessLevel { get; set; }

    /// <summary>
    /// The keys this permission is not much use without (GU-118): advice for the policy editor, ignored
    /// by the check. Filled from the definition on startup.
    /// </summary>
    public List<string> Requires { get; set; } = new();

    /// <summary>
    /// The policy assignments that include this permission.
    /// </summary>
    public ICollection<PolicyPermission> PolicyPermissions { get; set; } = new List<PolicyPermission>();
}
