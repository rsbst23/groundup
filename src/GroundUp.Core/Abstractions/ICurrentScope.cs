using GroundUp.Core.Scopes;

namespace GroundUp.Core.Abstractions;

/// <summary>
/// The scope the current request works in: the session's scope when it has one below the tenant,
/// else the current tenant, else System. The auth module reads it from the token; without it, the
/// default uses <see cref="ITenantContext"/>.
/// </summary>
public interface ICurrentScope
{
    /// <summary>
    /// The current scope, or null when not even the System level exists yet (levels not synced).
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<ScopeRef?> GetAsync(CancellationToken cancellationToken = default);
}
