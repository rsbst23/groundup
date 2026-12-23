using GroundUp.Core.Scopes;

namespace GroundUp.Core.Security;

/// <summary>
/// Whether a role and a policy may be named in a grant at a scope (GU-40, Requirement 3.1): they must be usable there,
/// owned at the scope or above it, so a grant never points at another organization's roles. The auth module implements
/// it; without it nothing may be granted.
/// </summary>
public interface IAccessGrantTargets
{
    /// <summary>True when <paramref name="roleId"/> is usable at <paramref name="scope"/>.</summary>
    Task<bool> IsRoleUsableAtAsync(Guid roleId, ScopeRef scope, CancellationToken cancellationToken = default);

    /// <summary>True when <paramref name="policyId"/> is usable at <paramref name="scope"/>.</summary>
    Task<bool> IsPolicyUsableAtAsync(Guid policyId, ScopeRef scope, CancellationToken cancellationToken = default);
}
