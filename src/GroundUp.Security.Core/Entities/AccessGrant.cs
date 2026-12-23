using GroundUp.Core.Entities;

namespace GroundUp.Security.Core.Entities;

/// <summary>
/// A grant as an admin sets it (GU-40): <see cref="RoleId"/> has <see cref="PolicyId"/> on one securable item, a
/// container or a record. Stored beside the secured records, in the same database context (D11); the role and the
/// policy may live in another context, so they have no foreign key.
/// </summary>
public sealed class AccessGrant : BaseEntity, ITenantEntity, IAuditable
{
    /// <inheritdoc />
    public Guid TenantId { get; set; }

    /// <summary>The scope the item belongs to (a project, a case).</summary>
    public Guid ScopeId { get; set; }

    /// <summary>The item's type, as named at setup (a container type or a secured type).</summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>The container's or record's id.</summary>
    public Guid ItemId { get; set; }

    /// <summary>The role the grant is for.</summary>
    public Guid RoleId { get; set; }

    /// <summary>The policy whose Allows and Denies apply to the item for holders of the role.</summary>
    public Guid PolicyId { get; set; }

    /// <inheritdoc />
    public DateTime CreatedAt { get; set; }

    /// <inheritdoc />
    public string? CreatedBy { get; set; }

    /// <inheritdoc />
    public DateTime? UpdatedAt { get; set; }

    /// <inheritdoc />
    public string? UpdatedBy { get; set; }
}
