using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Entities;

namespace GroundUp.Auth.Core.Entities;

/// <summary>
/// Represents an organizational tenant. Tenants support hierarchy via
/// <see cref="ParentTenantId"/> and own roles, user memberships, and configuration.
/// </summary>
public sealed class Tenant : BaseEntity, IAuditable, ISoftDeletable
{
    /// <summary>
    /// The display name of the tenant.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// URL-friendly unique identifier for the tenant.
    /// </summary>
    public string Slug { get; set; } = string.Empty;

    /// <summary>
    /// The type of tenant (Standard or Enterprise).
    /// </summary>
    public TenantType TenantType { get; set; }

    /// <summary>
    /// How users can join this tenant.
    /// </summary>
    public OnboardingMode OnboardingMode { get; set; }

    /// <summary>
    /// Optional parent tenant identifier for hierarchical tenancy.
    /// </summary>
    public Guid? ParentTenantId { get; set; }

    /// <summary>
    /// Navigation property to the parent tenant, if any.
    /// </summary>
    public Tenant? Parent { get; set; }

    /// <summary>
    /// Child tenants in the hierarchy.
    /// </summary>
    public ICollection<Tenant> Children { get; set; } = new List<Tenant>();

    /// <summary>
    /// Optional identity provider realm name for SSO federation.
    /// </summary>
    public string? RealmName { get; set; }

    /// <summary>
    /// Whether the tenant is active. Defaults to true.
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Set while an enterprise organization is being created (GU-69): its realm, client and first admin
    /// are not all in place yet. Such a tenant is also inactive, so its host and address do not resolve.
    /// Null once it is Active. The provisioning sweep removes tenants left with an old value.
    /// </summary>
    public DateTime? ProvisioningStartedAt { get; set; }

    /// <summary>
    /// The role given to people who join this tenant through the default-tenant sign-in or
    /// sign-up (GU-95). Stored by id, so renaming the role does not affect it. Null for none.
    /// Never a built-in role.
    /// </summary>
    public Guid? DefaultRoleId { get; set; }

    /// <summary>
    /// The default role (see <see cref="DefaultRoleId"/>).
    /// </summary>
    public Role? DefaultRole { get; set; }

    /// <summary>
    /// Who joins an enterprise organization at their first sign-in on its host (GU-69). Standard organizations
    /// ignore it.
    /// </summary>
    public JoinPolicy JoinPolicy { get; set; } = JoinPolicy.Open;

    /// <summary>
    /// The company's identity provider as its alias in the organization's realm (GU-69). When set, sign-in on the
    /// organization's host goes straight to it (<c>kc_idp_hint</c>). Null for none.
    /// </summary>
    public string? IdentityProviderAlias { get; set; }

    /// <summary>
    /// When the organization's realm closed registration after its first admin accepted (GU-69). Null while it is
    /// open or not yet known to be closed; the enterprise sweep closes it then.
    /// </summary>
    public DateTime? RegistrationClosedAt { get; set; }

    /// <inheritdoc />
    public DateTime CreatedAt { get; set; }

    /// <inheritdoc />
    public string? CreatedBy { get; set; }

    /// <inheritdoc />
    public DateTime? UpdatedAt { get; set; }

    /// <inheritdoc />
    public string? UpdatedBy { get; set; }

    /// <inheritdoc />
    public bool IsDeleted { get; set; }

    /// <inheritdoc />
    public DateTime? DeletedAt { get; set; }

    /// <inheritdoc />
    public string? DeletedBy { get; set; }
}
