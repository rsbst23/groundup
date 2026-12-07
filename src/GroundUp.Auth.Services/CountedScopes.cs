using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services;

/// <summary>
/// The scopes whose role assignments count at a scope (GU-105 design §5.1): the scope itself, then each
/// parent while the level of the scope just visited inherits roles. With Tenant inheriting and
/// Workspace not:
/// <list type="bullet">
///   <item>Acme West → [Acme West, Acme, System].</item>
///   <item>Case 1042 → [Case 1042].</item>
///   <item>System → [System].</item>
/// </list>
/// </summary>
public static class CountedScopes
{
    /// <summary>
    /// The counted scopes of <paramref name="chain"/>'s first scope, most specific first.
    /// </summary>
    /// <param name="chain">The scope and every scope above it.</param>
    /// <param name="levels">The registered levels by id. A level that is missing counts as not inheriting.</param>
    public static IReadOnlyList<ScopeRef> Of(ScopeChain chain, IReadOnlyDictionary<Guid, ScopeLevelDto> levels)
    {
        ArgumentNullException.ThrowIfNull(chain);
        ArgumentNullException.ThrowIfNull(levels);

        var counted = new List<ScopeRef> { chain.Scope.Scope };
        for (var i = 1; i < chain.Nodes.Count; i++)
        {
            var previousLevelId = chain.Nodes[i - 1].Scope.LevelId;
            if (!levels.TryGetValue(previousLevelId, out var previousLevel) || !previousLevel.InheritsRoles)
            {
                break;
            }

            counted.Add(chain.Nodes[i].Scope);
        }

        return counted;
    }
}
