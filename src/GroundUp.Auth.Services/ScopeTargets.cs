using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services;

/// <summary>
/// Resolves the scope an operation targets (GU-105 design §8.1): the current scope, or a scope the
/// caller names that is the current scope or below it (agreed with Rob in task 10, so a URL cannot
/// reach sideways into another tenant). Who may act there is the operation's own check.
/// </summary>
internal static class ScopeTargets
{
    /// <summary>
    /// The target's chain: the current scope's when <paramref name="target"/> is null, else the named
    /// scope's when the current scope is on it.
    /// </summary>
    /// <returns>The chain; 404 "Scope not found." for no current scope, an unknown level or scope, or one outside the current scope.</returns>
    public static async Task<OperationResult<ScopeChain>> ResolveAsync(
        ScopeTargetDto? target,
        ICurrentScope currentScope,
        IScopeChainService chains,
        IScopeLevelRegistry levels,
        CancellationToken cancellationToken = default)
    {
        var current = await currentScope.GetAsync(cancellationToken);
        if (current is null)
        {
            return NotFound();
        }

        if (target is null)
        {
            var currentChain = await chains.GetChainAsync(current.Value, cancellationToken);
            return currentChain is null ? NotFound() : OperationResult<ScopeChain>.Ok(currentChain);
        }

        var level = string.IsNullOrWhiteSpace(target.LevelKey) ? null : await levels.GetAsync(target.LevelKey.Trim(), cancellationToken);
        var chain = level is null || target.ScopeId == Guid.Empty
            ? null
            : await chains.GetChainAsync(new ScopeRef(level.Id, target.ScopeId), cancellationToken);
        return chain is not null && chain.Nodes.Any(n => n.Scope == current.Value)
            ? OperationResult<ScopeChain>.Ok(chain)
            : NotFound();
    }

    private static OperationResult<ScopeChain> NotFound() => OperationResult<ScopeChain>.NotFound("Scope not found.");
}
