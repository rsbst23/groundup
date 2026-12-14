using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Services.Scopes;

/// <summary>
/// A scope's implicit role (GU-116): "every member of the parent scope holds role R here", or none.
/// Applications map their own names onto it (for example Private, Limited, Open). Works the same from
/// a controller or called directly; it checks who may read or change it.
/// </summary>
public interface IScopeAccessService
{
    /// <summary>
    /// The scope's implicit role, or null when it has none. Anyone who may enter the scope may read it.
    /// </summary>
    /// <param name="levelKey">The scope's level.</param>
    /// <param name="scopeId">The scope.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The role or null; 401 when nobody is signed in; 404 <c>SCOPE_NOT_FOUND</c> for a scope that does not exist or that the caller may not enter.</returns>
    Task<OperationResult<ImplicitRoleDto?>> GetImplicitRoleAsync(string levelKey, Guid scopeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets the scope's implicit role, or clears it when <paramref name="roleId"/> is null. Who may: as
    /// for granting the role to everyone at the scope (<c>auth.roles.assign</c> at the scope, or above
    /// with <c>auth.scopes.manage-below</c>, holding the role's permissions). Changing or clearing also
    /// needs the right to remove the role it replaces. Setting the role the scope already has changes nothing.
    /// </summary>
    /// <param name="levelKey">The scope's level.</param>
    /// <param name="scopeId">The scope.</param>
    /// <param name="roleId">The role, visible at the scope and assignable at its level; null for none.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The role or null; 404 for an unknown scope or role; 400 <c>SCOPE_HAS_NO_PARENT</c> for System and
    /// the scopes directly under it, <c>ROLE_IS_BUILT_IN</c> or <c>ROLE_NOT_ASSIGNABLE_HERE</c>; 403 when
    /// the caller may not grant or remove the role there.
    /// </returns>
    Task<OperationResult<ImplicitRoleDto?>> SetImplicitRoleAsync(
        string levelKey, Guid scopeId, Guid? roleId, CancellationToken cancellationToken = default);
}
