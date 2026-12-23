using GroundUp.Core.Scopes;
using GroundUp.Core.Security;
using GroundUp.Security.Core.Configuration;

namespace GroundUp.Security.Core;

/// <summary>
/// The mode of a secured type at a scope (GU-40, D8). By default the type's mode from setup; the settings module's
/// provider (task 4) lets a scope choose its own. Off whenever no real access resolver is registered (no auth).
/// </summary>
public interface IAccessModeProvider
{
    /// <summary>The mode of <paramref name="type"/> at <paramref name="scope"/>.</summary>
    Task<AccessMode> GetModeAsync(SecuredType type, ScopeRef scope, CancellationToken cancellationToken = default);
}
