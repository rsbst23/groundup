using GroundUp.Core.Entities;

namespace GroundUp.Auth.Core.Entities;

/// <summary>
/// The implicit role of a scope (GU-116): every member of the parent scope holds <see cref="RoleId"/>
/// at the scope, without a membership row per person. At most one per scope; no row means none.
/// Levels and scopes live outside the auth context, so the level and scope ids have no foreign key.
/// </summary>
/// <remarks>
/// The parent is stored so the permission check and the children list do not need the application's
/// scope hierarchy. Scopes do not move today; an operation that reparents a scope must update this row.
/// </remarks>
public sealed class ScopeImplicitRole : BaseEntity, IAuditable
{
    /// <summary>The scope's level (a <c>ScopeLevels</c> id, no foreign key).</summary>
    public Guid LevelId { get; set; }

    /// <summary>The scope.</summary>
    public Guid ScopeId { get; set; }

    /// <summary>The parent scope's level.</summary>
    public Guid ParentLevelId { get; set; }

    /// <summary>The parent scope, whose members hold the role.</summary>
    public Guid ParentScopeId { get; set; }

    /// <summary>The role the parent's members hold at the scope (foreign key, Restrict).</summary>
    public Guid RoleId { get; set; }

    /// <summary>Navigation property to the role.</summary>
    public Role Role { get; set; } = null!;

    /// <inheritdoc />
    public DateTime CreatedAt { get; set; }

    /// <inheritdoc />
    public string? CreatedBy { get; set; }

    /// <inheritdoc />
    public DateTime? UpdatedAt { get; set; }

    /// <inheritdoc />
    public string? UpdatedBy { get; set; }
}
