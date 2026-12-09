using GroundUp.Auth.Core;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services;

/// <summary>
/// Who may make a scope their current one (GU-105 design §6), shared by the session (set-scope,
/// set-tenant, refresh) and the scope picker (task 13): a System Admin, an Active member there, a
/// holder of a role counted there (a parent tenant's role in a child tenant), or someone who may manage
/// it from above (<see cref="PermissionKeysAuth.ScopesManageBelow"/> at its parent or higher). The
/// permission checks are cached per user, so asking for several scopes of one chain is cheap.
/// </summary>
internal sealed class ScopeEntryRule
{
    private readonly IPermissionService _permissions;
    private readonly IMembershipRepository _memberships;
    private readonly ScopeRightFinder _rightFinder;

    public ScopeEntryRule(IPermissionService permissions, IMembershipRepository memberships)
    {
        _permissions = permissions;
        _memberships = memberships;
        _rightFinder = new ScopeRightFinder(permissions);
    }

    /// <summary>Whether the user may enter the chain's scope.</summary>
    /// <param name="userId">The user.</param>
    /// <param name="chain">The scope's chain, the scope first.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<bool> CanEnterAsync(Guid userId, ScopeChain chain, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chain);
        if (userId == Guid.Empty)
        {
            return false;
        }

        if (await _permissions.IsSystemAdminAsync(userId, cancellationToken))
        {
            return true;
        }

        var membership = await _memberships.GetAsync(userId, chain.Scope.Scope, cancellationToken);
        if (membership is { Success: true, Data.IsActive: true })
        {
            return true;
        }

        var report = await _permissions.GetEffectivePermissionsAsync(userId, chain.Scope.Scope, cancellationToken);
        if (report.Permissions.Grants.Count > 0)
        {
            return true;
        }

        return chain.Nodes.Count > 1
            && await CanManageBelowAsync(userId, new ScopeChain(chain.Nodes.Skip(1).ToList()), cancellationToken);
    }

    /// <summary>
    /// Whether the user may manage the scopes below the chain's scope: <c>auth.scopes.manage-below</c>
    /// there or above (<see cref="ScopeRightFinder"/>). System Admins and Admins hold it.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="chain">The scope's chain, the scope first.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<bool> CanManageBelowAsync(Guid userId, ScopeChain chain, CancellationToken cancellationToken = default)
        => await _rightFinder.FindAsync(userId, PermissionKeysAuth.ScopesManageBelow, chain, cancellationToken) is not null;
}
