using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services;

/// <summary>
/// Guards against removing the last active System Admin, and the last active Tenant Admin of a
/// top-level tenant (GU-105 design §5.3, Requirement 7.3). A tenant with a parent tenant has no guard:
/// an Admin above it can always assign a new one. Before a Tenant Admin role assignment of a
/// top-level tenant is removed, this guard checks how many active users hold Tenant Admin there. If
/// exactly one remains, removal is rejected.
/// </summary>
public sealed class LastAdminGuard
{
    private readonly IUserRoleRepository _userRoleRepository;
    private readonly IScopeChainService? _chains;
    private readonly IScopeLevelRegistry? _levels;

    /// <summary>
    /// Initializes a new instance of <see cref="LastAdminGuard"/>.
    /// </summary>
    /// <param name="userRoleRepository">Repository for querying role assignments.</param>
    /// <param name="chains">Finds a tenant's parent. Optional: without it every tenant is treated as top-level (the stricter choice).</param>
    /// <param name="levels">The registered levels, used with <paramref name="chains"/>.</param>
    public LastAdminGuard(IUserRoleRepository userRoleRepository, IScopeChainService? chains = null, IScopeLevelRegistry? levels = null)
    {
        _userRoleRepository = userRoleRepository;
        _chains = chains;
        _levels = levels;
    }

    /// <summary>
    /// Whether the tenant sits directly under System. An unknown tenant or a broken chain counts as
    /// top-level, so the guard still applies.
    /// </summary>
    private async Task<bool> IsTopLevelAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        if (_chains is null || _levels is null)
        {
            return true;
        }

        var scope = await AuthScopeRefs.ForTenantAsync(_levels, tenantId, cancellationToken);
        var chain = scope is { } s ? await _chains.GetChainAsync(s, cancellationToken) : null;
        return chain is null || chain.Nodes.Count < 2 || chain.Nodes[1].LevelKey == ScopeLevelKeys.System;
    }

    /// <summary>
    /// Validates whether a Tenant Admin role assignment can be removed from the specified user
    /// in the given tenant. Rejects removal if the user is the last active Tenant Admin.
    /// </summary>
    /// <param name="userId">The user whose Tenant Admin assignment is being removed.</param>
    /// <param name="tenantId">The tenant from which the Tenant Admin is being removed.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// A successful result with <c>true</c> if removal is permitted (2+ TenantAdmins exist),
    /// or a 409 conflict result with error code "LAST_ADMIN" if this is the sole Tenant Admin.
    /// </returns>
    public async Task<OperationResult<bool>> CanRemoveTenantAdminAsync(
        Guid userId,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        if (!await IsTopLevelAsync(tenantId, cancellationToken))
        {
            return OperationResult<bool>.Ok(true);
        }

        var activeAdminsResult = await _userRoleRepository
            .GetTenantAdminHoldersAsync(tenantId, cancellationToken);

        if (!activeAdminsResult.Success || activeAdminsResult.Data is null)
        {
            // If we can't determine the count, err on the side of safety
            return OperationResult<bool>.Fail(
                "Unable to verify the Tenant Admin count. Removal blocked for safety.", 409, AuthErrorCodes.LastAdmin);
        }

        var adminUserIds = activeAdminsResult.Data
            .Select(holder => holder.UserId)
            .ToHashSet();

        // Removing the role from someone who does not actively hold it leaves the count unchanged
        if (!adminUserIds.Contains(userId))
        {
            return OperationResult<bool>.Ok(true);
        }

        if (adminUserIds.Count <= 1)
        {
            return OperationResult<bool>.Fail(
                "Cannot remove the last Tenant Admin from the tenant. At least one Tenant Admin must remain.", 409, AuthErrorCodes.LastAdmin);
        }

        return OperationResult<bool>.Ok(true);
    }

    /// <summary>
    /// Validates whether the System Admin role can be removed from the specified user. Rejects removal
    /// if the user is the last active System Admin, including a System Admin removing it from themself.
    /// </summary>
    /// <param name="userId">The user losing the role.</param>
    /// <param name="superAdminRoleId">The System Admin role.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// A successful result with <c>true</c> if removal is permitted, or a 409 conflict result with error
    /// code <c>LAST_SUPERADMIN</c> if this is the only active SuperAdmin (or the count cannot be determined).
    /// </returns>
    public async Task<OperationResult<bool>> CanRemoveSuperAdminAsync(
        Guid userId,
        Guid superAdminRoleId,
        CancellationToken cancellationToken = default)
    {
        var holdersResult = await _userRoleRepository.GetActiveHolderIdsAsync(superAdminRoleId, cancellationToken);
        if (!holdersResult.Success || holdersResult.Data is null)
        {
            return OperationResult<bool>.Fail(
                "Unable to verify the System Admin count. Removal blocked for safety.", 409, AuthErrorCodes.LastSuperAdmin);
        }

        if (!holdersResult.Data.Contains(userId))
        {
            return OperationResult<bool>.Ok(true);
        }

        if (holdersResult.Data.Count <= 1)
        {
            return OperationResult<bool>.Fail(
                "Cannot remove the last System Admin. Grant System Admin to another user first.", 409, AuthErrorCodes.LastSuperAdmin);
        }

        return OperationResult<bool>.Ok(true);
    }

    /// <summary>
    /// Whether a user may leave a scope, or be removed from it (GU-105 design §5.3): at System the last
    /// active System Admin may not (<c>LAST_SUPERADMIN</c>); at a top-level tenant the last active
    /// Tenant Admin may not (<c>LAST_ADMIN</c>); deeper scopes have no guard.
    /// </summary>
    /// <param name="userId">The user leaving or being removed.</param>
    /// <param name="chain">The scope's chain, the scope first.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<OperationResult<bool>> CanLeaveScopeAsync(
        Guid userId,
        ScopeChain chain,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chain);
        if (chain.Scope.LevelKey == ScopeLevelKeys.System)
        {
            var grants = await _userRoleRepository.GetScopedGrantsAsync(userId, [ScopeIds.System], cancellationToken);
            if (!grants.Success || grants.Data is null)
            {
                return OperationResult<bool>.Fail(
                    "Unable to verify the System Admin count. Removal blocked for safety.", 409, AuthErrorCodes.LastSuperAdmin);
            }

            var systemAdmin = grants.Data.FirstOrDefault(g => g.IsBuiltIn && g.ScopeId == ScopeIds.System);
            return systemAdmin is null
                ? OperationResult<bool>.Ok(true)
                : await CanRemoveSuperAdminAsync(userId, systemAdmin.RoleId, cancellationToken);
        }

        var directlyUnderSystem = chain.Nodes.Count >= 2 && chain.Nodes[1].LevelKey == ScopeLevelKeys.System;
        return directlyUnderSystem && chain.Scope.LevelKey == ScopeLevelKeys.Tenant
            ? await CanLeaveTenantAsync(userId, chain.Scope.Scope.ScopeId, cancellationToken)
            : OperationResult<bool>.Ok(true);
    }

    /// <summary>
    /// Validates whether a user may leave a tenant without leaving it with no Tenant Admin.
    /// Members who are not Tenant Admins may always leave. A Tenant Admin may leave only if at
    /// least one other active Tenant Admin remains in the tenant.
    /// </summary>
    /// <param name="userId">The user who wants to leave.</param>
    /// <param name="tenantId">The tenant being left.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// A successful result with <c>true</c> if the user may leave, or a 409 conflict result with
    /// error code "LAST_ADMIN" if the user is the only active Tenant Admin (or the admin count
    /// cannot be determined).
    /// </returns>
    public async Task<OperationResult<bool>> CanLeaveTenantAsync(
        Guid userId,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        if (!await IsTopLevelAsync(tenantId, cancellationToken))
        {
            return OperationResult<bool>.Ok(true);
        }

        var activeAdminsResult = await _userRoleRepository
            .GetTenantAdminHoldersAsync(tenantId, cancellationToken);

        if (!activeAdminsResult.Success || activeAdminsResult.Data is null)
        {
            // If we can't determine the admin set, err on the side of safety
            return OperationResult<bool>.Fail(
                "Unable to verify the Tenant Admin count. Leaving the tenant is blocked for safety.", 409, AuthErrorCodes.LastAdmin);
        }

        var adminUserIds = activeAdminsResult.Data
            .Select(holder => holder.UserId)
            .ToHashSet();

        // Regular members never affect the Tenant Admin count
        if (!adminUserIds.Contains(userId))
        {
            return OperationResult<bool>.Ok(true);
        }

        if (adminUserIds.Count <= 1)
        {
            return OperationResult<bool>.Fail(
                "You are the only Tenant Admin of this organization. Assign another Tenant Admin before leaving.", 409, AuthErrorCodes.LastAdmin);
        }

        return OperationResult<bool>.Ok(true);
    }
}
