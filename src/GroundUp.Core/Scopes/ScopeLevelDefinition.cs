namespace GroundUp.Core.Scopes;

/// <summary>
/// A level as registered in code. <c>ScopeLevelSeeder</c> syncs every registration to the level table.
/// </summary>
/// <param name="Key">Stable key: lower case letters, digits and hyphens (for example "workspace").</param>
/// <param name="Name">Display name (for example "Workspace").</param>
/// <param name="ParentKey">The parent level's key; null only for System.</param>
/// <param name="InheritsRoles">Whether roles held at the parent scope also count at this level.</param>
/// <param name="AllowsNesting">Whether a scope's parent may be of the same level.</param>
/// <param name="DisplayOrder">Display ordering for UI rendering.</param>
/// <param name="Description">Optional description.</param>
/// <param name="MembershipRule">Who may become a member of a scope of this level (default: a member of any scope above).</param>
public sealed record ScopeLevelDefinition(
    string Key,
    string Name,
    string? ParentKey,
    bool InheritsRoles,
    bool AllowsNesting,
    int DisplayOrder,
    string? Description = null,
    MembershipRule MembershipRule = MembershipRule.AnyAncestor);
