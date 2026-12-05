using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Entities;

namespace GroundUp.Auth.Core.Entities;

/// <summary>
/// A role, owned at a scope (GU-105) and assignable at one level. Roles group policies and are
/// assigned to users at a scope via <see cref="UserRole"/>. Levels and scopes live outside the auth
/// context, so the level and scope ids have no foreign key.
/// </summary>
public sealed class Role : BaseEntity, IAuditable
{
    /// <summary>
    /// The display name of the role.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Optional description of the role's purpose.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// The category label of this role (System, Application, or Workspace). Kept until the web console
    /// moves to assignable levels (GU-105c); <see cref="AssignableLevelId"/> carries the meaning.
    /// </summary>
    public RoleType RoleType { get; set; }

    /// <summary>The level of the owner scope.</summary>
    public Guid OwnerLevelId { get; set; }

    /// <summary>The scope that owns the role; it applies there and below.</summary>
    public Guid OwnerScopeId { get; set; }

    /// <summary>The level at which the role can be assigned.</summary>
    public Guid AssignableLevelId { get; set; }

    /// <summary>
    /// A built-in level Admin (one per level, owned at System): cannot be renamed, deleted or given
    /// policies, and passes every check at the scope where it is assigned.
    /// </summary>
    public bool IsBuiltIn { get; set; }

    /// <summary>
    /// The policies assigned to this role.
    /// </summary>
    public ICollection<RolePolicy> RolePolicies { get; set; } = new List<RolePolicy>();

    /// <summary>
    /// The user assignments for this role.
    /// </summary>
    public ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();

    /// <inheritdoc />
    public DateTime CreatedAt { get; set; }

    /// <inheritdoc />
    public string? CreatedBy { get; set; }

    /// <inheritdoc />
    public DateTime? UpdatedAt { get; set; }

    /// <inheritdoc />
    public string? UpdatedBy { get; set; }
}
