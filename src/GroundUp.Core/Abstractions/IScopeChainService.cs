using GroundUp.Core.Scopes;

namespace GroundUp.Core.Abstractions;

/// <summary>
/// Walks a scope up to System through the registered hierarchies. Cached per scope.
/// </summary>
public interface IScopeChainService
{
    /// <summary>Most chains are a handful of scopes; a longer one is treated as broken.</summary>
    const int MaxDepth = 32;

    /// <summary>
    /// The chain from <paramref name="scope"/> up to System, or null when the scope does not exist,
    /// its level has no hierarchy, a parent is at a level the registrations do not allow, or the chain
    /// is longer than <see cref="MaxDepth"/> (a cycle in hand-edited data). The last three are logged
    /// as warnings. Callers treat null as "not found" or "no permission".
    /// </summary>
    /// <param name="scope">The scope to start from.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<ScopeChain?> GetChainAsync(ScopeRef scope, CancellationToken cancellationToken = default);

    /// <summary>
    /// Drops the cached chain of <paramref name="scope"/> (after its parent changed or it was deleted).
    /// Chains of scopes below it expire with the cache lifetime.
    /// </summary>
    /// <param name="scope">The scope.</param>
    void Evict(ScopeRef scope);
}
