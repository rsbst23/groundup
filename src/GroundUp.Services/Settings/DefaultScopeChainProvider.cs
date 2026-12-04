using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;

namespace GroundUp.Services.Settings;

/// <summary>
/// Default implementation of <see cref="IScopeChainProvider"/>. Builds the chain Tenant, then
/// System (most specific first) from <see cref="ITenantContext"/>. The Tenant entry is included
/// only when a tenant context is active and the Tenant level is registered; the System entry is
/// always included when the level exists.
/// <para>
/// Consuming applications override this for complex hierarchies
/// (e.g., User → Team → Tenant → System) by registering their own
/// <see cref="IScopeChainProvider"/> implementation.
/// </para>
/// </summary>
public sealed class DefaultScopeChainProvider : IScopeChainProvider
{
    private readonly ITenantContext _tenantContext;
    private readonly IScopeLevelRegistry _levels;

    /// <summary>
    /// Initializes a new instance of <see cref="DefaultScopeChainProvider"/>.
    /// </summary>
    /// <param name="tenantContext">Provides the current tenant identity.</param>
    /// <param name="levels">Looks up levels by key.</param>
    public DefaultScopeChainProvider(ITenantContext tenantContext, IScopeLevelRegistry levels)
    {
        _tenantContext = tenantContext;
        _levels = levels;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SettingScopeEntry>> GetScopeChainAsync(
        CancellationToken cancellationToken = default)
    {
        // The chain is ordered most specific first (see IScopeChainProvider): Tenant, then System.
        var chain = new List<SettingScopeEntry>();

        // Include the Tenant level only when a tenant context is active
        if (_tenantContext.TenantId != Guid.Empty)
        {
            var tenantLevel = await _levels.GetAsync(ScopeLevelKeys.Tenant, cancellationToken);
            if (tenantLevel is not null)
            {
                chain.Add(new SettingScopeEntry(tenantLevel.Id, _tenantContext.TenantId));
            }
        }

        // Always include the System level last (scope = null for system-wide settings)
        var systemLevel = await _levels.GetAsync(ScopeLevelKeys.System, cancellationToken);
        if (systemLevel is not null)
        {
            chain.Add(new SettingScopeEntry(systemLevel.Id, null));
        }

        return chain;
    }
}
