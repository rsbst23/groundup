using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Core.Security;

namespace GroundUp.Auth.Services.Authorization;

/// <summary>
/// The auth module's <see cref="IAccessGrantTargets"/> (GU-40): a role or a policy is usable at a scope when it is visible
/// there, owned at the scope or along its chain (the same rule as the role and policy pages at that scope).
/// </summary>
public sealed class AccessGrantTargets : IAccessGrantTargets
{
    private readonly IRoleRepository _roles;
    private readonly IPolicyRepository _policies;
    private readonly IScopeChainService _chains;

    /// <summary>Initializes a new instance of the <see cref="AccessGrantTargets"/> class.</summary>
    public AccessGrantTargets(IRoleRepository roles, IPolicyRepository policies, IScopeChainService chains)
    {
        _roles = roles;
        _policies = policies;
        _chains = chains;
    }

    /// <inheritdoc />
    public async Task<bool> IsRoleUsableAtAsync(Guid roleId, ScopeRef scope, CancellationToken cancellationToken = default)
        => await _chains.GetChainAsync(scope, cancellationToken) is { } chain
            && (await _roles.GetAtAsync(roleId, chain, cancellationToken)).Success;

    /// <inheritdoc />
    public async Task<bool> IsPolicyUsableAtAsync(Guid policyId, ScopeRef scope, CancellationToken cancellationToken = default)
        => await _chains.GetChainAsync(scope, cancellationToken) is { } chain
            && (await _policies.GetAtAsync(policyId, chain, cancellationToken)).Success;
}
