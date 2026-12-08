using GroundUp.Core.Results;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services.Scopes;

/// <summary>
/// Access when an application creates or deletes a scope of its own levels (GU-105 design §7), for
/// example a workspace. The application saves and deletes its own rows; this service keeps the auth
/// data in step: the creator becomes the new scope's Admin, and a deleted scope leaves no memberships,
/// assignments, roles or policies behind. Organization provisioning uses it for new tenants.
/// <para>
/// The auth data lives in the auth module's context, which an application may point at another
/// database than its own, so the two cannot share one transaction. Call
/// <see cref="CanCreateUnderAsync"/> first, save the scope, call <see cref="OnScopeCreatedAsync"/>,
/// and delete the scope again if that fails. On delete, call <see cref="OnScopeDeletedAsync"/>
/// before deleting the scope's row, and keep the row if it fails.
/// </para>
/// </summary>
public interface IScopeLifecycleService
{
    /// <summary>
    /// Whether <paramref name="creatorUserId"/> may create a scope under <paramref name="parent"/>: a
    /// System Admin, or an Active member of the parent. Directly under System anyone signed in may
    /// (organization creation decides who may create organizations).
    /// </summary>
    /// <returns>Success; 401 without a user; 403 when not a member of the parent; 404 for an unknown parent.</returns>
    Task<OperationResult> CanCreateUnderAsync(ScopeRef parent, Guid creatorUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// After the scope was saved: the creator's membership there (under their membership of the
    /// parent), then the level's built-in Admin role, in one transaction. A System Admin who is not a
    /// member of the parent gets neither: they can already enter and manage it.
    /// </summary>
    /// <returns>Success; 403 when the creator may not create it; 404 for an unknown scope; 500 when the level has no Admin role.</returns>
    Task<OperationResult> OnScopeCreatedAsync(ScopeRef scope, Guid creatorUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Before the scope is deleted: its memberships and every membership below them, their role
    /// assignments, and the roles and policies it owns are removed in one transaction; then caches are
    /// evicted and the members' sessions in a deleted tenant end. Nothing changes when a role or policy
    /// it owns is still used outside it.
    /// </summary>
    /// <returns>Success; 409 <c>CONFLICT</c> listing what still uses the scope's roles or policies.</returns>
    Task<OperationResult> OnScopeDeletedAsync(ScopeRef scope, CancellationToken cancellationToken = default);
}
