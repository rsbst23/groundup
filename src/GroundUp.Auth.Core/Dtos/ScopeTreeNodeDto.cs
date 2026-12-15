namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// One scope of the scope picker's tree (GU-105 task 13). The client builds the tree from the parent
/// links and loads a branch's children on demand (<c>GET /api/scopes/{levelKey}/{scopeId}/children</c>).
/// </summary>
/// <param name="LevelKey">The level key (for example "tenant").</param>
/// <param name="ScopeId">The scope id.</param>
/// <param name="Name">Display name.</param>
/// <param name="ParentLevelKey">The parent's level key; null only for System.</param>
/// <param name="ParentScopeId">The parent's id; null only for System.</param>
/// <param name="CanEnter">
/// Whether the caller may make it their current scope. False for a scope shown only because it leads
/// to one they may enter (the picker shows it grey).
/// </param>
/// <param name="Key">The scope's key at its level, for addresses (GU-117); null for System and levels without keys.</param>
public sealed record ScopeTreeNodeDto(
    string LevelKey,
    Guid ScopeId,
    string Name,
    string? ParentLevelKey,
    Guid? ParentScopeId,
    bool CanEnter,
    string? Key = null);
