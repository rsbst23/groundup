using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Entities;

namespace GroundUp.Auth.Core.Entities;

/// <summary>
/// A user's membership at one scope (GU-105): the System scope, a tenant, a workspace, and so on.
/// Replaces <c>UserTenant</c>. Levels and scopes live outside the auth context, so
/// <see cref="LevelId"/> and <see cref="ScopeId"/> have no foreign key.
/// </summary>
public sealed class Membership : BaseEntity, IAuditable
{
    /// <summary>The user (foreign key).</summary>
    public Guid UserId { get; set; }

    /// <summary>Navigation property to the user.</summary>
    public User User { get; set; } = null!;

    /// <summary>The level of <see cref="ScopeId"/> (a <c>ScopeLevels</c> id, no foreign key).</summary>
    public Guid LevelId { get; set; }

    /// <summary>The scope (for a tenant, the tenant id; for System, <c>ScopeIds.System</c>).</summary>
    public Guid ScopeId { get; set; }

    /// <summary>
    /// The user's membership at the parent scope; null directly under System. Restrict delete, so the
    /// database refuses an orphan.
    /// </summary>
    public Guid? ParentMembershipId { get; set; }

    /// <summary>Navigation property to the parent membership.</summary>
    public Membership? ParentMembership { get; set; }

    /// <summary>
    /// The identity provider user identifier for this membership; set only on Tenant-level memberships.
    /// Null while the membership belongs to a pending user who has not signed in yet.
    /// </summary>
    public string? ExternalUserId { get; set; }

    /// <summary>The membership state. Defaults to <see cref="MembershipStatus.Active"/>.</summary>
    public MembershipStatus Status { get; set; } = MembershipStatus.Active;

    /// <inheritdoc />
    public DateTime CreatedAt { get; set; }

    /// <inheritdoc />
    public string? CreatedBy { get; set; }

    /// <inheritdoc />
    public DateTime? UpdatedAt { get; set; }

    /// <inheritdoc />
    public string? UpdatedBy { get; set; }
}
