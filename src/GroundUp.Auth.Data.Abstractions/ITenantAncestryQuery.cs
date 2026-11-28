using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Data.Abstractions;

/// <summary>
/// Reads a tenant's chain of parents (through <c>ParentTenantId</c>) in one query (GU-103). The
/// implementation is provider-specific (a recursive query), so it lives in the data project.
/// System-level read: it ignores the current tenant. Soft-deleted tenants stay in the chain (the
/// structure does not change); their grants are ignored elsewhere.
/// </summary>
public interface ITenantAncestryQuery
{
    /// <summary>The most levels a chain may have; a longer walk stops and is reported incomplete.</summary>
    public const int MaxDepth = 32;

    /// <summary>
    /// The tenant, then its parents up to the top, at most <see cref="MaxDepth"/> tenants.
    /// </summary>
    /// <param name="tenantId">The tenant to start from.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The chain; an empty, complete chain for an unknown tenant.</returns>
    Task<OperationResult<TenantChainDto>> GetChainAsync(Guid tenantId, CancellationToken cancellationToken = default);
}
