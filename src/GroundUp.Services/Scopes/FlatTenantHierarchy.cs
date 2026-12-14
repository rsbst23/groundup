using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;

namespace GroundUp.Services.Scopes;

/// <summary>
/// The Tenant level's stand-in hierarchy for applications without the auth module, where tenants are
/// only ids in <see cref="ITenantContext"/>: any non-empty id is a top-level tenant named by its id,
/// directly under System, with no children. The auth module's hierarchy (over <c>AuthTenants</c>)
/// takes precedence whenever it is registered.
/// </summary>
public sealed class FlatTenantHierarchy : IScopeHierarchy
{
    /// <inheritdoc />
    public string LevelKey => ScopeLevelKeys.Tenant;

    /// <inheritdoc />
    public Task<IReadOnlyList<ScopeNodeInfo>> GetAncestorsAsync(Guid scopeId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ScopeNodeInfo>>(IsTenant(scopeId) ? [Node(scopeId)] : []);

    /// <inheritdoc />
    public Task<IReadOnlyList<ScopeNodeInfo>> GetNodesAsync(IReadOnlyCollection<Guid> scopeIds, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ScopeNodeInfo>>(scopeIds.Where(IsTenant).Distinct().Select(Node).ToList());

    /// <inheritdoc />
    public Task<PaginatedData<ScopeNodeInfo>> GetChildrenAsync(
        string parentLevelKey, Guid parentScopeId, FilterParams filter, IReadOnlyCollection<Guid>? onlyScopeIds = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult(ScopeNodePages.Empty(filter));

    /// <inheritdoc />
    /// <remarks>Stand-in tenants are only ids, known to no list, so nothing is found.</remarks>
    public Task<IReadOnlyList<ScopeNodeInfo>> SearchAsync(string term, int limit, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ScopeNodeInfo>>([]);

    private static bool IsTenant(Guid scopeId) => scopeId != Guid.Empty && scopeId != ScopeIds.System;

    private static ScopeNodeInfo Node(Guid scopeId)
        => new(scopeId, scopeId.ToString(), ScopeLevelKeys.System, ScopeIds.System);
}
