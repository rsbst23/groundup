using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Services;

/// <summary>
/// Guards against removing the last active Tenant Admin from a tenant, and the last active System Admin.
/// Before a Tenant Admin role assignment is removed, this guard checks how many
/// active users hold Tenant Admin in the tenant. If exactly one remains, removal is rejected.
/// </summary>
public sealed class LastAdminGuard
{
    private readonly IUserRoleRepository _userRoleRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="LastAdminGuard"/>.
    /// </summary>
    /// <param name="userRoleRepository">Repository for querying role assignments.</param>
    public LastAdminGuard(IUserRoleRepository userRoleRepository)
    {
        _userRoleRepository = userRoleRepository;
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
