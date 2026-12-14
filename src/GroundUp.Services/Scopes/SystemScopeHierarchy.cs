using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;

namespace GroundUp.Services.Scopes;

/// <summary>
/// The System level's hierarchy: exactly one scope, <see cref="ScopeIds.System"/>, with no parent.
/// No System scope is the child of anything, so it has no children of its own level.
/// </summary>
public sealed class SystemScopeHierarchy : IScopeHierarchy
{
    private static readonly ScopeNodeInfo SystemNode = new(ScopeIds.System, "System", null, null);

    /// <inheritdoc />
    public string LevelKey => ScopeLevelKeys.System;

    /// <inheritdoc />
    public Task<IReadOnlyList<ScopeNodeInfo>> GetAncestorsAsync(Guid scopeId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ScopeNodeInfo>>(scopeId == ScopeIds.System ? [SystemNode] : []);

    /// <inheritdoc />
    public Task<IReadOnlyList<ScopeNodeInfo>> GetNodesAsync(IReadOnlyCollection<Guid> scopeIds, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ScopeNodeInfo>>(scopeIds.Contains(ScopeIds.System) ? [SystemNode] : []);

    /// <inheritdoc />
    public Task<PaginatedData<ScopeNodeInfo>> GetChildrenAsync(
        string parentLevelKey, Guid parentScopeId, FilterParams filter, IReadOnlyCollection<Guid>? onlyScopeIds = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult(ScopeNodePages.Empty(filter));

    /// <inheritdoc />
    public Task<IReadOnlyList<ScopeNodeInfo>> SearchAsync(string term, int limit, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ScopeNodeInfo>>(
            limit > 0 && SystemNode.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ? [SystemNode] : []);
}
