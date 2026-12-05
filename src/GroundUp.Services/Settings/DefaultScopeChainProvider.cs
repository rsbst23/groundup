using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;

namespace GroundUp.Services.Settings;

/// <summary>
/// Default implementation of <see cref="IScopeChainProvider"/>: the chain of the current scope
/// (<see cref="ICurrentScope"/>) through the registered hierarchies, most specific first, for example
/// Workspace → Tenant → parent tenants → System. Settings use the whole chain whatever the levels'
/// <c>InheritsRoles</c> flags: values cascade down every level.
/// <para>
/// When the chain cannot be built (an unknown or broken scope), the chain is the current scope and
/// System, so a stale tenant id still reads the System values.
/// </para>
/// </summary>
public sealed class DefaultScopeChainProvider : IScopeChainProvider
{
    private readonly ICurrentScope _currentScope;
    private readonly IScopeChainService _chains;
    private readonly IScopeLevelRegistry _levels;

    /// <summary>
    /// Initializes a new instance of <see cref="DefaultScopeChainProvider"/>.
    /// </summary>
    /// <param name="currentScope">The request's scope.</param>
    /// <param name="chains">Walks a scope up to System.</param>
    /// <param name="levels">Looks up the System level for the fallback.</param>
    public DefaultScopeChainProvider(ICurrentScope currentScope, IScopeChainService chains, IScopeLevelRegistry levels)
    {
        _currentScope = currentScope;
        _chains = chains;
        _levels = levels;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SettingScopeEntry>> GetScopeChainAsync(
        CancellationToken cancellationToken = default)
    {
        if (await _currentScope.GetAsync(cancellationToken) is not { } current)
        {
            return [];
        }

        var chain = await _chains.GetChainAsync(current, cancellationToken);
        if (chain is not null)
        {
            return chain.Nodes.Select(n => new SettingScopeEntry(n.Scope.LevelId, n.Scope.ScopeId)).ToList();
        }

        // Fallback: the scope itself, then System
        var entries = new List<SettingScopeEntry> { new(current.LevelId, current.ScopeId) };
        var systemLevel = await _levels.GetAsync(ScopeLevelKeys.System, cancellationToken);
        if (systemLevel is not null && systemLevel.Id != current.LevelId)
        {
            entries.Add(new SettingScopeEntry(systemLevel.Id, ScopeIds.System));
        }

        return entries;
    }
}
