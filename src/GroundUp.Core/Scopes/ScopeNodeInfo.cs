namespace GroundUp.Core.Scopes;

/// <summary>
/// One scope as an <see cref="Abstractions.IScopeHierarchy"/> describes it: its id and name at the
/// hierarchy's level, and its parent by level key. Hierarchies work with keys so they need no level ids.
/// </summary>
/// <param name="ScopeId">The scope at the hierarchy's level.</param>
/// <param name="Name">Display name (for example the tenant or team name).</param>
/// <param name="ParentLevelKey">The parent's level key; null only for the System scope.</param>
/// <param name="ParentScopeId">The parent's id; null only for the System scope.</param>
/// <param name="Key">
/// The scope's key at its level, for addresses (GU-117): an organization's slug, an application
/// level's key such as a project key; null for System and for levels without keys.
/// </param>
/// <param name="Tags">
/// Short labels the hierarchy gives the scope, which scope lists show beside its name (GU-69: an organization's
/// <c>enterprise</c>, or <c>provisioning</c> while it is being created); null for none.
/// </param>
public sealed record ScopeNodeInfo(
    Guid ScopeId, string Name, string? ParentLevelKey, Guid? ParentScopeId, string? Key = null, IReadOnlyList<string>? Tags = null);
