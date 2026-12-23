using GroundUp.Core.Scopes;
using GroundUp.Core.Security;

namespace GroundUp.Security;

/// <summary>Without the auth module there are no roles or policies to grant (GU-40): nothing is usable. The auth module replaces it.</summary>
public sealed class NoAccessGrantTargets : IAccessGrantTargets
{
    /// <inheritdoc />
    public Task<bool> IsRoleUsableAtAsync(Guid roleId, ScopeRef scope, CancellationToken cancellationToken = default) => Task.FromResult(false);

    /// <inheritdoc />
    public Task<bool> IsPolicyUsableAtAsync(Guid policyId, ScopeRef scope, CancellationToken cancellationToken = default) => Task.FromResult(false);
}
