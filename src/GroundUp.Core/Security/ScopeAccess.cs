using GroundUp.Core.Scopes;

namespace GroundUp.Core.Security;

/// <summary>A person's access at one scope, for one permission (see <see cref="RecordAccess"/>).</summary>
/// <param name="Scope">The scope.</param>
/// <param name="FeatureHeld">
/// The person holds the feature permission at the scope (as the permission check decides it, so a built-in Admin and
/// a System Admin hold it). Without it, the scope's secured records are not visible whatever the grants say (D1).
/// </param>
/// <param name="PairKeys">
/// <see cref="AccessPairKey"/> of each role the person holds at the scope, assigned there or above or through an
/// implicit role. A built-in Admin's role is one of them, with no bypass (D9).
/// </param>
public sealed record ScopeAccess(ScopeRef Scope, bool FeatureHeld, IReadOnlyList<Guid> PairKeys)
{
    /// <summary>Nothing at <paramref name="scope"/>.</summary>
    public static ScopeAccess None(ScopeRef scope) => new(scope, false, []);
}
