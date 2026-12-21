using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Scopes;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace GroundUp.Services.Scopes;

/// <summary>
/// <see cref="IScopeChainService"/> over the registered <see cref="IScopeHierarchy"/> implementations.
/// <para>
/// The walk asks each level's hierarchy once (<see cref="IScopeHierarchy.GetAncestorsAsync"/> returns a
/// tenant and its parent tenants in one read), so Team → Tenant → Tenant → System is two queries.
/// Every parent must be at the level's registered parent level, or at the same level when the level
/// allows nesting. Chains are cached for <see cref="CacheDuration"/>; a rename or a move shows after
/// that at the latest, or at once on this instance after <see cref="Evict"/>.
/// </para>
/// </summary>
public sealed class ScopeChainService : IScopeChainService
{
    /// <summary>How long a chain is cached.</summary>
    public static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(15);

    private readonly IScopeLevelRegistry _levels;
    private readonly IReadOnlyDictionary<string, IScopeHierarchy> _hierarchies;
    private readonly IMemoryCache _cache;
    private readonly ILogger<ScopeChainService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScopeChainService"/> class.
    /// </summary>
    /// <param name="levels">The registered levels.</param>
    /// <param name="hierarchies">Every registered hierarchy; see <see cref="SelectHierarchies"/>.</param>
    /// <param name="cache">Caches chains.</param>
    /// <param name="logger">Logger.</param>
    public ScopeChainService(
        IScopeLevelRegistry levels,
        IEnumerable<IScopeHierarchy> hierarchies,
        IMemoryCache cache,
        ILogger<ScopeChainService> logger)
    {
        _levels = levels;
        _hierarchies = SelectHierarchies(hierarchies);
        _cache = cache;
        _logger = logger;
    }

    /// <summary>
    /// One hierarchy per level key: the last one registered, except that <see cref="FlatTenantHierarchy"/>
    /// (the stand-in used without the auth module) never wins over another Tenant hierarchy.
    /// </summary>
    /// <param name="hierarchies">The registered hierarchies, in registration order.</param>
    public static IReadOnlyDictionary<string, IScopeHierarchy> SelectHierarchies(IEnumerable<IScopeHierarchy> hierarchies)
    {
        var selected = new Dictionary<string, IScopeHierarchy>(StringComparer.Ordinal);
        foreach (var hierarchy in hierarchies)
        {
            if (hierarchy is FlatTenantHierarchy
                && selected.TryGetValue(hierarchy.LevelKey, out var existing)
                && existing is not FlatTenantHierarchy)
            {
                continue;
            }

            selected[hierarchy.LevelKey] = hierarchy;
        }

        return selected;
    }

    /// <inheritdoc />
    public async Task<ScopeChain?> GetChainAsync(ScopeRef scope, CancellationToken cancellationToken = default)
    {
        var cacheKey = CacheKey(scope);
        if (_cache.TryGetValue(cacheKey, out ScopeChain? cached) && cached is not null)
        {
            return cached;
        }

        var chain = await WalkAsync(scope, cancellationToken);
        if (chain is not null)
        {
            _cache.Set(cacheKey, chain, CacheDuration);
        }

        return chain;
    }

    /// <inheritdoc />
    public void Evict(ScopeRef scope) => _cache.Remove(CacheKey(scope));

    private static string CacheKey(ScopeRef scope) => $"scope-chain:{scope.LevelId}:{scope.ScopeId}";

    private async Task<ScopeChain?> WalkAsync(ScopeRef start, CancellationToken cancellationToken)
    {
        var level = await _levels.GetAsync(start.LevelId, cancellationToken);
        if (level is null)
        {
            _logger.LogWarning("Scope chain: level {LevelId} is not registered", start.LevelId);
            return null;
        }

        var nodes = new List<ScopeNode>();
        var scopeId = start.ScopeId;

        while (true)
        {
            if (!_hierarchies.TryGetValue(level.Key, out var hierarchy))
            {
                _logger.LogWarning("Scope chain: the {LevelKey} level has no hierarchy registered", level.Key);
                return null;
            }

            var infos = await hierarchy.GetAncestorsAsync(scopeId, cancellationToken);
            if (infos.Count == 0 || infos[0].ScopeId != scopeId)
            {
                // An unknown scope is a normal answer (a stale id); not worth a warning
                _logger.LogDebug("Scope chain: {LevelKey} scope {ScopeId} does not exist", level.Key, scopeId);
                return null;
            }

            for (var i = 0; i < infos.Count; i++)
            {
                var info = infos[i];
                var isLast = i == infos.Count - 1;

                // Inside one level's answer every parent is the next entry, at the same level
                if (!isLast && (info.ParentLevelKey != level.Key || info.ParentScopeId != infos[i + 1].ScopeId || !level.AllowsNesting))
                {
                    _logger.LogWarning("Scope chain: {LevelKey} scope {ScopeId} has an inconsistent parent", level.Key, info.ScopeId);
                    return null;
                }

                ScopeRef? parent = null;
                if (info.ParentLevelKey is not null && info.ParentScopeId is { } parentScopeId)
                {
                    var parentLevel = await _levels.GetAsync(info.ParentLevelKey, cancellationToken);
                    if (parentLevel is null || !IsAllowedParent(level, parentLevel))
                    {
                        _logger.LogWarning(
                            "Scope chain: {LevelKey} scope {ScopeId} has a parent at the {ParentLevelKey} level, which the registrations do not allow",
                            level.Key, info.ScopeId, info.ParentLevelKey);
                        return null;
                    }

                    parent = new ScopeRef(parentLevel.Id, parentScopeId);
                }

                nodes.Add(new ScopeNode(new ScopeRef(level.Id, info.ScopeId), level.Key, info.Name, parent, info.Key, info.Tags));
                if (nodes.Count > IScopeChainService.MaxDepth)
                {
                    _logger.LogWarning(
                        "Scope chain from {LevelId}/{ScopeId} is deeper than {MaxDepth} scopes or has a cycle",
                        start.LevelId, start.ScopeId, IScopeChainService.MaxDepth);
                    return null;
                }
            }

            var top = nodes[^1];
            if (top.Parent is not { } next)
            {
                if (level.ParentLevelId is not null)
                {
                    _logger.LogWarning("Scope chain: {LevelKey} scope {ScopeId} has no parent", level.Key, top.Scope.ScopeId);
                    return null;
                }

                return new ScopeChain(nodes);
            }

            level = (await _levels.GetAsync(next.LevelId, cancellationToken))!;
            scopeId = next.ScopeId;
        }
    }

    /// <summary>The registered parent level, or the level itself when it allows nesting.</summary>
    private static bool IsAllowedParent(ScopeLevelDto level, ScopeLevelDto parent)
        => parent.Id == level.ParentLevelId || (parent.Id == level.Id && level.AllowsNesting);
}
