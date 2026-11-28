using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Entities;

namespace GroundUp.Auth.Core.Entities;

/// <summary>
/// Junction entity linking a <see cref="Policy"/> to a <see cref="Permission"/>, with the
/// <see cref="Effect"/> the policy has on it (GU-103). A policy has one effect per permission.
/// </summary>
public sealed class PolicyPermission : BaseEntity, IAuditable
{
    /// <summary>
    /// The policy identifier (foreign key).
    /// </summary>
    public Guid PolicyId { get; set; }

    /// <summary>
    /// Navigation property to the associated policy.
    /// </summary>
    public Policy Policy { get; set; } = null!;

    /// <summary>
    /// The permission identifier (foreign key).
    /// </summary>
    public Guid PermissionId { get; set; }

    /// <summary>
    /// Navigation property to the associated permission.
    /// </summary>
    public Permission Permission { get; set; } = null!;

    /// <summary>
    /// Whether the policy allows or denies the permission. Defaults to <see cref="PermissionEffect.Allow"/>.
    /// </summary>
    public PermissionEffect Effect { get; set; } = PermissionEffect.Allow;

    /// <inheritdoc />
    public DateTime CreatedAt { get; set; }

    /// <inheritdoc />
    public string? CreatedBy { get; set; }

    /// <inheritdoc />
    public DateTime? UpdatedAt { get; set; }

    /// <inheritdoc />
    public string? UpdatedBy { get; set; }
}
