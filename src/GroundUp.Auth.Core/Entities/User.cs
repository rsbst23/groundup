using GroundUp.Core.Entities;

namespace GroundUp.Auth.Core.Entities;

/// <summary>
/// Represents an authenticated user in the system. Users connect to tenants
/// via <see cref="UserTenant"/> and receive role assignments via <see cref="UserRole"/>.
/// </summary>
public sealed class User : BaseEntity, IAuditable
{
    /// <summary>
    /// The external identity provider user identifier (e.g., the <c>sub</c> claim).
    /// Null for a pending user who was invited but has not signed in yet.
    /// </summary>
    public string? ExternalUserId { get; set; }

    /// <summary>
    /// The identity-provider realm this user's account belongs to (GU-69): null for the shared realm,
    /// the realm's name for an enterprise organization's realm. A person with accounts in two realms is
    /// two users. Set when the user is created and never changed; lookups by email search one realm only,
    /// so a sign-in or invitation in one realm never claims or reuses a user of another.
    /// </summary>
    public string? RealmName { get; set; }

    /// <summary>
    /// The user's email address.
    /// </summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>
    /// The user's display name shown in the UI.
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// Whether the user account is active. Defaults to true.
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Set when this pending user was merged into another user who accepted their invitation.
    /// The record is kept so references to it still resolve.
    /// </summary>
    public Guid? MergedIntoUserId { get; set; }

    /// <summary>
    /// The user's memberships, at every scope.
    /// </summary>
    public ICollection<Membership> Memberships { get; set; } = new List<Membership>();

    /// <summary>
    /// The role assignments for this user.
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
