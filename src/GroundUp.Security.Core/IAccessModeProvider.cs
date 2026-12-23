using GroundUp.Core.Scopes;
using GroundUp.Core.Security;
using GroundUp.Security.Core.Configuration;

namespace GroundUp.Security.Core;

/// <summary>
/// The mode and the recompute of a secured type at a scope (GU-40, D7, D8): the type's settings along the scope's chain,
/// which default to the setup's. The mode is Off whenever no real access resolver is registered (no auth).
/// </summary>
public interface IAccessModeProvider
{
    /// <summary>The mode of <paramref name="type"/> at <paramref name="scope"/>.</summary>
    Task<AccessMode> GetModeAsync(SecuredType type, ScopeRef scope, CancellationToken cancellationToken = default);

    /// <summary>When grant changes of <paramref name="type"/> at <paramref name="scope"/> are recomputed.</summary>
    Task<RecomputeMode> GetRecomputeAsync(SecuredType type, ScopeRef scope, CancellationToken cancellationToken = default);
}
