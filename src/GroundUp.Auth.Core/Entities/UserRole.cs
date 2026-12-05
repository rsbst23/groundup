using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Entities;

namespace GroundUp.Auth.Core.Entities;

/// <summary>
/// Assigns a <see cref="Role"/> to a <see cref="User"/> at a scope (GU-105). The level and scope ids
/// have no foreign key.
/// </summary>
public sealed class UserRole : BaseEntity, IAuditable
{
    /// <summary>
    /// The user identifier (foreign key).
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Navigation property to the associated user.
    /// </summary>
    public User User { get; set; } = null!;

    /// <summary>
    /// The role identifier (foreign key).
    /// </summary>
    public Guid RoleId { get; set; }

    /// <summary>
    /// Navigation property to the associated role.
    /// </summary>
    public Role Role { get; set; } = null!;

    /// <summary>The level of <see cref="ScopeId"/>.</summary>
    public Guid LevelId { get; set; }

    /// <summary>The scope the role is assigned at.</summary>
    public Guid ScopeId { get; set; }

    /// <summary>
    /// Why this assignment exists. Defaults to <see cref="RoleAssignmentSource.Manual"/>.
    /// </summary>
    public RoleAssignmentSource Source { get; set; } = RoleAssignmentSource.Manual;

    /// <inheritdoc />
    public DateTime CreatedAt { get; set; }

    /// <inheritdoc />
    public string? CreatedBy { get; set; }

    /// <inheritdoc />
    public DateTime? UpdatedAt { get; set; }

    /// <inheritdoc />
    public string? UpdatedBy { get; set; }
}
