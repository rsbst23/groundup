using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services;

/// <summary>
/// Resolves a user's effective permissions at a scope (GU-105). The roles that count at a scope are
/// the ones assigned at its counted scopes (<see cref="CountedScopes"/>) through an Active membership
/// there; GU-103's rules then apply (Deny wins, a built-in Admin role allows every key at its scope).
/// A System Admin holds every permission at every scope (D18). Results are cached per user and scope.
/// </summary>
public interface IPermissionService
{
    /// <summary>
    /// Checks whether the user holds a permission at the current scope (<c>ICurrentScope</c>: the
    /// session's scope, else the current tenant, else System). The <c>[RequiresPermission]</c>
    /// interceptor uses this.
    /// </summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="permissionKey">The permission key to check (e.g., "settings.read").</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if the user holds the permission at the current scope; otherwise false.</returns>
    Task<bool> HasPermissionAsync(Guid userId, string permissionKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether the user holds at least one of the permissions at the current scope.
    /// </summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="permissionKeys">The permission keys to check.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if the user holds at least one of the permissions; otherwise false.</returns>
    Task<bool> HasAnyPermissionAsync(Guid userId, IEnumerable<string> permissionKeys, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the permission keys a policy allows the user at the current scope (Denies removed).
    /// A built-in Admin role or System Admin adds no keys here; use <see cref="GetPermissionSummaryAsync"/>.
    /// </summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A deduplicated set of permission key strings.</returns>
    Task<HashSet<string>> GetUserPermissionsAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether the user holds a permission at <paramref name="scope"/>, whatever the current
    /// scope. An unknown scope, or one whose chain is broken, is refused.
    /// </summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="permissionKey">The permission key.</param>
    /// <param name="scope">The scope the permission is needed at.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<bool> HasPermissionAtScopeAsync(Guid userId, string permissionKey, ScopeRef scope, CancellationToken cancellationToken = default);

    /// <summary>
    /// The decision for a permission at <paramref name="scope"/> (GU-91): <see cref="EffectiveDecision.Allowed"/>
    /// when held, <see cref="EffectiveDecision.Denied"/> when an explicit Deny refuses it, else
    /// <see cref="EffectiveDecision.NotGranted"/>. Lets a caller tell a Deny apart from nothing granted,
    /// for example so a Deny at a scope beats a right held above it. A System Admin is always allowed;
    /// an unknown scope is not granted. Same cached data as <see cref="HasPermissionAtScopeAsync"/>.
    /// </summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="permissionKey">The permission key.</param>
    /// <param name="scope">The scope the permission is needed at.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<EffectiveDecision> GetDecisionAtScopeAsync(Guid userId, string permissionKey, ScopeRef scope, CancellationToken cancellationToken = default);

    /// <summary>
    /// The user's effective permissions at <paramref name="scope"/>, read fresh (not cached), with the
    /// grants behind them, for explanations. Uses the same rule as <see cref="HasPermissionAtScopeAsync"/>.
    /// </summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="scope">The scope to explain.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<EffectivePermissionsReport> GetEffectivePermissionsAsync(Guid userId, ScopeRef scope, CancellationToken cancellationToken = default);

    /// <summary>
    /// What the user may do at the current scope (GU-96): <c>AllPermissions</c> for a System Admin and
    /// for a holder of a built-in Admin role counted there (they pass every check), otherwise their
    /// permission keys and Denies, sorted.
    /// </summary>
    /// <param name="userId">The user identifier (<see cref="Guid.Empty"/> gives nothing).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<GroundUp.Auth.Core.Dtos.PermissionSummaryDto> GetPermissionSummaryAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// True when the user holds the System level's built-in Admin role at the System scope through an
    /// Active System membership. Not cached: one query.
    /// </summary>
    /// <param name="userId">The user identifier (<see cref="Guid.Empty"/> gives false).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<bool> IsSystemAdminAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The roles the user holds at <paramref name="scope"/>: assigned at its counted scopes through an Active
    /// membership, or held through an implicit role (GU-40, for object-level grants). From the same cached data as
    /// <see cref="HasPermissionAtScopeAsync"/>. A System Admin gets their real roles here, no bypass; nothing for an
    /// unknown scope, a broken chain or a failed read.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetRoleIdsAtScopeAsync(Guid userId, ScopeRef scope, CancellationToken cancellationToken = default);
}
