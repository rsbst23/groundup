using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Models;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Services;

/// <summary>
/// Manages authentication session operations including tenant selection and token refresh.
/// Orchestrates between user-tenant membership queries and token generation to provide
/// a complete session lifecycle for authenticated users.
/// </summary>
public interface IAuthSessionService
{
    /// <summary>
    /// Selects a tenant for the authenticated user's session.
    /// If <paramref name="tenantId"/> is null and the user belongs to exactly one tenant,
    /// auto-selects that tenant and returns a token. If the user belongs to multiple tenants,
    /// returns the list of available tenants for explicit selection.
    /// If <paramref name="tenantId"/> is specified, validates membership and issues a scoped token.
    /// </summary>
    /// <param name="userId">The authenticated user's identifier.</param>
    /// <param name="tenantId">The tenant to select, or null to trigger auto-select or list.</param>
    /// <param name="originalAuthTime">
    /// The original authentication time to preserve on the reissued token.
    /// When provided (tenant re-selection from an existing GroundUp token), the value is preserved.
    /// When null (first issuance from a pending-selection Keycloak principal), auth_time is set to the current UTC time.
    /// </param>
    /// <returns>
    /// A successful result containing the tenant selection response,
    /// or a forbidden result if the user does not belong to the specified tenant.
    /// Returns unauthorized when <paramref name="originalAuthTime"/> is older than the absolute session lifetime,
    /// so tenant selection cannot extend a session past its cap.
    /// </returns>
    Task<OperationResult<SetTenantResponseDto>> SetTenantAsync(Guid userId, Guid? tenantId, DateTimeOffset? originalAuthTime = null);

    /// <summary>
    /// Tenant selection for a caller authenticated with an identity-provider token (for example a
    /// Keycloak Bearer token), whose subject is the provider's user id rather than a GroundUp user id.
    /// Resolves the GroundUp user, then behaves as <see cref="SetTenantAsync"/> for a first issuance
    /// (<c>auth_time</c> = now).
    /// </summary>
    /// <param name="externalUserId">The identity provider's subject (<c>sub</c>).</param>
    /// <param name="tenantId">The tenant to select, or null to trigger auto-select or list.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>As <see cref="SetTenantAsync"/>; 404 with error code <c>USER_NOT_FOUND</c> when no GroundUp user has that subject.</returns>
    Task<OperationResult<SetTenantResponseDto>> SetTenantForExternalUserAsync(
        string externalUserId, Guid? tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Issues a tenantless token for a signed-in user: identity only, no current tenant.
    /// Used after sign-in when the user has not chosen a tenant yet, and after the user leaves
    /// the tenant their session was scoped to.
    /// </summary>
    /// <param name="userId">The authenticated user's identifier.</param>
    /// <param name="originalAuthTime">
    /// The original authentication time to preserve. When null, auth_time is set to the current UTC time.
    /// </param>
    /// <returns>The token, or not-found if the user does not exist or is inactive.</returns>
    Task<OperationResult<string>> IssueTenantlessSessionAsync(Guid userId, DateTimeOffset? originalAuthTime = null);

    /// <summary>
    /// Refreshes the token for the specified user and tenant with fresh roles.
    /// Re-validates tenant membership before issuing a new token.
    /// The original authentication time is preserved on the reissued token so the
    /// absolute session lifetime cap is measured from the original login, not from each refresh.
    /// </summary>
    /// <param name="userId">The authenticated user's identifier.</param>
    /// <param name="tenantId">The tenant to refresh the token for.</param>
    /// <param name="originalAuthTime">The original authentication time from the current token's auth_time claim.</param>
    /// <param name="scopeClaim">
    /// The current token's <c>scp</c> claim, if any (GU-105). It is kept when the scope still exists under
    /// <paramref name="tenantId"/>; otherwise it is dropped and the new token's scope is the tenant.
    /// </param>
    /// <returns>
    /// A successful result containing the new token string,
    /// or a forbidden result if the user no longer belongs to the tenant.
    /// </returns>
    Task<OperationResult<string>> RefreshTokenAsync(Guid userId, Guid tenantId, DateTimeOffset originalAuthTime, string? scopeClaim = null);

    /// <summary>
    /// Selects the session's current scope (GU-105) and issues a token for it: <c>tid</c> is the scope's
    /// owning tenant and <c>scp</c> the scope. A Tenant-level scope is the same as
    /// <see cref="SetTenantAsync"/> (and clears <c>scp</c>).
    /// <para>
    /// Who may (design §6): a System Admin, an Active member of the scope, a holder of a role counted
    /// there, or someone holding <c>auth.scopes.manage-below</c> above it (Admins above do). The System
    /// scope gives a tenantless session (its current scope is System).
    /// </para>
    /// </summary>
    /// <param name="userId">The authenticated user's identifier.</param>
    /// <param name="levelKey">The scope's level key.</param>
    /// <param name="scopeId">The scope.</param>
    /// <param name="originalAuthTime">The current token's auth_time, preserved; null sets it to now.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The token; 404 for an unknown level or scope; 400 for a scope below System with no owning tenant;
    /// 403 when the user may not enter it; 401 <c>REAUTH_REQUIRED</c> past the absolute lifetime.
    /// </returns>
    Task<OperationResult<string>> SetScopeAsync(
        Guid userId, string levelKey, Guid scopeId, DateTimeOffset? originalAuthTime, CancellationToken cancellationToken = default);

    /// <summary>
    /// A page of the scopes of <paramref name="levelKey"/> under a parent scope that the user can switch
    /// to with <see cref="SetScopeAsync"/> (for a picker). The parent is at the level's parent level.
    /// Every child for someone who may manage below the parent (a System Admin, an Admin at or above it,
    /// <c>auth.scopes.manage-below</c>); otherwise the children where the user is an Active member.
    /// </summary>
    /// <param name="userId">The authenticated user's identifier.</param>
    /// <param name="levelKey">The level to list (below Tenant, for example "workspace").</param>
    /// <param name="parentScopeId">The parent scope (for a workspace, its tenant).</param>
    /// <param name="filter">Paging and search by name.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The page; 404 for an unknown level or parent; 400 for System or Tenant; 403 when the user may not enter the parent.</returns>
    Task<OperationResult<PaginatedData<ScopeItemDto>>> ListSwitchableScopesAsync(
        Guid userId, string levelKey, Guid parentScopeId, FilterParams filter, CancellationToken cancellationToken = default);

    /// <summary>
    /// The session's current scope for <c>GET /auth/me</c>: the <c>scp</c> claim's scope when present,
    /// else the token's tenant. A session without a tenant is at System, shown only to a System Admin or
    /// System member (GU-105 G4); null otherwise, and when the scope cannot be found.
    /// </summary>
    /// <param name="userId">The session's user.</param>
    /// <param name="tenantId">The token's tenant, if any.</param>
    /// <param name="scopeClaim">The token's <c>scp</c> claim, if any.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<SessionScopeDto?> DescribeScopeAsync(Guid userId, Guid? tenantId, string? scopeClaim, CancellationToken cancellationToken = default);
}
