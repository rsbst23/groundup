using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services.Scopes;

/// <summary>
/// Who holds a scope's implicit role (GU-116 design §§3, 5): a user who qualifies at the scope's parent,
/// through an Active membership there or an explicit assignment counted there. The permission check
/// works this out inside its grants query; this class answers the same question for the grant and
/// removal paths, which need a yes or no.
/// </summary>
public sealed class ImplicitAccess
{
    private readonly IScopeImplicitRoleRepository _implicitRoles;
    private readonly IMembershipRepository _memberships;
    private readonly IUserRoleRepository _userRoles;
    private readonly IScopeLevelRegistry _levels;

    /// <summary>Initializes a new instance of the <see cref="ImplicitAccess"/> class.</summary>
    public ImplicitAccess(
        IScopeImplicitRoleRepository implicitRoles,
        IMembershipRepository memberships,
        IUserRoleRepository userRoles,
        IScopeLevelRegistry levels)
    {
        _implicitRoles = implicitRoles;
        _memberships = memberships;
        _userRoles = userRoles;
        _levels = levels;
    }

    /// <summary>Whether the user holds the implicit role of the chain's scope.</summary>
    /// <param name="userId">The user.</param>
    /// <param name="chain">The scope's chain, the scope first.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<bool> HoldsAsync(Guid userId, ScopeChain chain, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chain);
        if (userId == Guid.Empty || chain.Nodes.Count < 3
            || await _implicitRoles.GetAsync(chain.Scope.Scope, cancellationToken) is null)
        {
            return false;
        }

        return await QualifiesAtAsync(userId, new ScopeChain(chain.Nodes.Skip(1).ToList()), cancellationToken);
    }

    /// <summary>
    /// Whether the user qualifies at the chain's scope for the implicit roles of its children: an Active
    /// membership there, or an explicit assignment (held through an Active membership) at one of its
    /// counted scopes.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="chain">The parent scope's chain, the parent first.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<bool> QualifiesAtAsync(Guid userId, ScopeChain chain, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chain);
        var membership = await _memberships.GetAsync(userId, chain.Scope.Scope, cancellationToken);
        if (membership is { Success: true, Data.IsActive: true })
        {
            return true;
        }

        var levels = (await _levels.GetAllAsync(cancellationToken)).ToDictionary(l => l.Id);
        var counted = CountedScopes.Of(chain, levels).Select(s => s.ScopeId).ToList();
        var grants = await _userRoles.GetScopedGrantsAsync(userId, counted, cancellationToken);
        return grants is { Success: true, Data.Count: > 0 };
    }
}
