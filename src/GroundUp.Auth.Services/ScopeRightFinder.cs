using GroundUp.Auth.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services;

/// <summary>
/// Finds where a caller holds a management right for a scope S (GU-105 design §5.3, §5.4): at S
/// itself (which counts the roles S inherits), or at an ancestor A where the caller holds both the
/// right and <see cref="PermissionKeysAuth.ScopesManageBelow"/>. Built-in Admins hold every key, so an
/// Admin above always qualifies. At most two cached checks per scope; chains are short.
/// </summary>
internal sealed class ScopeRightFinder
{
    private readonly IPermissionService _permissions;

    public ScopeRightFinder(IPermissionService permissions)
    {
        _permissions = permissions;
    }

    /// <summary>
    /// The first scope of <paramref name="chain"/>, from S upward, where the right counts for S; null
    /// when there is none.
    /// </summary>
    /// <param name="userId">The caller.</param>
    /// <param name="key">The right, such as <c>auth.roles.assign</c>.</param>
    /// <param name="chain">S's chain, S first.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<ScopeRef?> FindAsync(Guid userId, string key, ScopeChain chain, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chain);
        if (userId == Guid.Empty || chain.Nodes.Count == 0)
        {
            return null;
        }

        if (await _permissions.HasPermissionAtScopeAsync(userId, key, chain.Scope.Scope, cancellationToken))
        {
            return chain.Scope.Scope;
        }

        foreach (var node in chain.Nodes.Skip(1))
        {
            if (await _permissions.HasPermissionAtScopeAsync(userId, key, node.Scope, cancellationToken)
                && await _permissions.HasPermissionAtScopeAsync(userId, PermissionKeysAuth.ScopesManageBelow, node.Scope, cancellationToken))
            {
                return node.Scope;
            }
        }

        return null;
    }
}
