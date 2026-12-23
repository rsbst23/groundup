using GroundUp.Core.Scopes;

namespace GroundUp.Core.Security;

/// <summary>
/// The answer of <see cref="IRecordAccessResolver"/> for one permission.
/// </summary>
/// <param name="Scopes">Per scope asked about: the feature permission and the person's pair keys there.</param>
/// <param name="AllowingPolicies">The policies, usable at those scopes, that allow the permission.</param>
/// <param name="DenyingPolicies">The policies, usable at those scopes, that deny the permission.</param>
public sealed record RecordAccess(
    IReadOnlyList<ScopeAccess> Scopes,
    IReadOnlyList<Guid> AllowingPolicies,
    IReadOnlyList<Guid> DenyingPolicies)
{
    /// <summary>Nothing at <paramref name="scopes"/>: no feature permission, no roles, no policies.</summary>
    public static RecordAccess None(IEnumerable<ScopeRef> scopes) =>
        new(scopes.Distinct().Select(ScopeAccess.None).ToList(), [], []);

    /// <summary>The entry for <paramref name="scope"/>, or one with nothing when it was not asked about.</summary>
    public ScopeAccess For(ScopeRef scope) => Scopes.FirstOrDefault(s => s.Scope == scope) ?? ScopeAccess.None(scope);
}
