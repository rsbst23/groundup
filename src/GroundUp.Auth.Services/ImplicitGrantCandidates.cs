using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services;

/// <summary>
/// The counted scopes whose implicit role may apply at a scope (GU-116 design §3): each counted scope
/// whose parent is below System, with the parent's own counted scopes (whose explicit assignments
/// qualify a user at the parent). Scopes under System have no implicit role, so they are left out.
/// </summary>
public static class ImplicitGrantCandidates
{
    /// <summary>The candidates of <paramref name="chain"/>'s first scope, in counted order.</summary>
    /// <param name="chain">The scope and every scope above it.</param>
    /// <param name="levels">The registered levels by id.</param>
    public static IReadOnlyList<ImplicitGrantCandidate> Of(ScopeChain chain, IReadOnlyDictionary<Guid, ScopeLevelDto> levels)
    {
        ArgumentNullException.ThrowIfNull(chain);
        ArgumentNullException.ThrowIfNull(levels);
        var counted = CountedScopes.Of(chain, levels);
        var candidates = new List<ImplicitGrantCandidate>();
        for (var index = 0; index < counted.Count && index + 1 < chain.Nodes.Count; index++)
        {
            var parent = chain.Nodes[index + 1].Scope;
            if (parent.ScopeId == ScopeIds.System)
            {
                break;
            }

            var parentChain = new ScopeChain(chain.Nodes.Skip(index + 1).ToList());
            candidates.Add(new ImplicitGrantCandidate(
                counted[index].ScopeId,
                parent.ScopeId,
                CountedScopes.Of(parentChain, levels).Select(s => s.ScopeId).ToList()));
        }

        return candidates;
    }
}
