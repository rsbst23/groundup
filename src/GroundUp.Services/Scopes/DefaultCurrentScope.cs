using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;

namespace GroundUp.Services.Scopes;

/// <summary>
/// The current scope without the auth module: the current tenant (<see cref="ITenantContext"/>) when
/// one is set and the Tenant level is registered, else System. The auth module replaces it with one
/// that reads the session token.
/// </summary>
public sealed class DefaultCurrentScope : ICurrentScope
{
    private readonly ITenantContext _tenantContext;
    private readonly IScopeLevelRegistry _levels;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultCurrentScope"/> class.
    /// </summary>
    /// <param name="tenantContext">The current tenant.</param>
    /// <param name="levels">The registered levels.</param>
    public DefaultCurrentScope(ITenantContext tenantContext, IScopeLevelRegistry levels)
    {
        _tenantContext = tenantContext;
        _levels = levels;
    }

    /// <inheritdoc />
    public async Task<ScopeRef?> GetAsync(CancellationToken cancellationToken = default)
    {
        if (_tenantContext.TenantId != Guid.Empty)
        {
            var tenantLevel = await _levels.GetAsync(ScopeLevelKeys.Tenant, cancellationToken);
            if (tenantLevel is not null)
            {
                return new ScopeRef(tenantLevel.Id, _tenantContext.TenantId);
            }
        }

        var systemLevel = await _levels.GetAsync(ScopeLevelKeys.System, cancellationToken);
        return systemLevel is null ? null : new ScopeRef(systemLevel.Id, ScopeIds.System);
    }
}
