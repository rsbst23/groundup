using GroundUp.Core.Entities;

namespace GroundUp.Auth.Core.Entities;

/// <summary>
/// A policy that groups related permissions, owned at a scope (GU-105). Policies are attached to
/// roles via <see cref="RolePolicy"/>. The level and scope ids have no foreign key.
/// </summary>
public sealed class Policy : BaseEntity, IAuditable
{
    /// <summary>
    /// The display name of the policy.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Optional description of the policy's purpose.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>The level of the owner scope.</summary>
    public Guid OwnerLevelId { get; set; }

    /// <summary>The scope that owns the policy.</summary>
    public Guid OwnerScopeId { get; set; }

    /// <summary>
    /// The role assignments that include this policy.
    /// </summary>
    public ICollection<RolePolicy> RolePolicies { get; set; } = new List<RolePolicy>();

    /// <summary>
    /// The permissions included in this policy.
    /// </summary>
    public ICollection<PolicyPermission> PolicyPermissions { get; set; } = new List<PolicyPermission>();

    /// <inheritdoc />
    public DateTime CreatedAt { get; set; }

    /// <inheritdoc />
    public string? CreatedBy { get; set; }

    /// <inheritdoc />
    public DateTime? UpdatedAt { get; set; }

    /// <inheritdoc />
    public string? UpdatedBy { get; set; }
}
