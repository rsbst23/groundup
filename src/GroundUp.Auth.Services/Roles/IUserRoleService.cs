using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Services.Roles;

/// <summary>
/// Grants and removes a user's roles at the current scope, or at a scope below it, as the current user
/// (GU-68, GU-105). This is the
/// one public way to change role assignments; every call is checked against the grant rules:
/// <list type="bullet">
/// <item>System Admin: only a System Admin may grant or remove it.</item>
/// <item>A level's Admin role: a System Admin, or an Admin at the scope or above it.</item>
/// <item>Other roles: also holders of <c>auth.roles.assign</c> at the scope, or above it with
/// <c>auth.scopes.manage-below</c>.</item>
/// <item>Then every registered <see cref="IRoleAssignmentRule"/>.</item>
/// </list>
/// The tenant's last active Tenant Admin and the last active System Admin cannot lose that role.
/// The rules are checked in code, not with <c>[RequiresPermission]</c>, because they depend on the
/// target role, so the service is registered without <c>AddAuthorized</c> and checks the same way
/// for HTTP and SDK callers.
/// </summary>
public interface IUserRoleService
{
    /// <summary>
    /// Grants <paramref name="roleId"/> to <paramref name="userId"/> (source Manual). The user must be
    /// an Active member of the scope (409 <c>NOT_A_MEMBER</c>), and the role visible and assignable there.
    /// Granting a role the user already holds from this source changes nothing.
    /// </summary>
    /// <returns>
    /// The assignment; 401 when no user is signed in; 403 <c>FORBIDDEN</c> when the rules refuse;
    /// 404 when the role or membership does not exist.
    /// </returns>
    Task<OperationResult<UserRoleDto>> AssignRoleAsync(Guid userId, Guid roleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// As <see cref="AssignRoleAsync(Guid, Guid, CancellationToken)"/>, at <paramref name="at"/>: the
    /// current scope when null, else a scope at or below it (404 otherwise).
    /// </summary>
    Task<OperationResult<UserRoleDto>> AssignRoleAsync(Guid userId, Guid roleId, ScopeTargetDto? at, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes <paramref name="roleId"/> from <paramref name="userId"/>, whatever the source. Records a
    /// token revocation cutoff, because roles are part of issued tokens. Removing a role the user does
    /// not hold changes nothing.
    /// </summary>
    /// <returns>
    /// Success; 401 when no user is signed in; 403 <c>FORBIDDEN</c> when the rules refuse; 404 when the
    /// role does not exist; 409 <c>LAST_ADMIN</c> or <c>LAST_SUPERADMIN</c> for the last holder.
    /// </returns>
    Task<OperationResult> RemoveRoleAsync(Guid userId, Guid roleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// As <see cref="RemoveRoleAsync(Guid, Guid, CancellationToken)"/>, at <paramref name="at"/>: the
    /// current scope when null, else a scope at or below it (404 otherwise).
    /// </summary>
    Task<OperationResult> RemoveRoleAsync(Guid userId, Guid roleId, ScopeTargetDto? at, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the current user may grant <paramref name="roleId"/> at the current scope, for
    /// example to decide which roles an admin screen offers.
    /// </summary>
    Task<OperationResult<bool>> CanGrantRoleAsync(Guid roleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The roles the current user may give at the current scope, by name (GU-105 task 13): roles
    /// visible here and given at this scope's level, that the grant rules allow the caller to give. Needs
    /// no read permission: someone who manages members from above (auth.scopes.manage-below) sees what
    /// they may give, nothing more. At most 100.
    /// </summary>
    /// <returns>The roles; 401 when no user is signed in; 404 when there is no current scope.</returns>
    Task<OperationResult<IReadOnlyList<EntityRefDto>>> ListGrantableRolesAsync(CancellationToken cancellationToken = default);
}
