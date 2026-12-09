using GroundUp.Core.Scopes;

namespace GroundUp.Core.Dtos.Scopes;

/// <summary>
/// A registered scope level as stored (see <see cref="Entities.Scopes.ScopeLevel"/>).
/// </summary>
/// <param name="Id">Unique identifier.</param>
/// <param name="Key">Stable key, lower case (for example "tenant").</param>
/// <param name="Name">Display name (for example "Tenant").</param>
/// <param name="Description">Optional description.</param>
/// <param name="ParentLevelId">The parent level; null only for System.</param>
/// <param name="InheritsRoles">Whether roles held at the parent scope also count at this level.</param>
/// <param name="AllowsNesting">Whether a scope's parent may be of the same level.</param>
/// <param name="DisplayOrder">Display ordering for UI rendering.</param>
/// <param name="MembershipRule">Who may become a member of a scope of this level; ignored for System.</param>
public sealed record ScopeLevelDto(
    Guid Id,
    string Key,
    string Name,
    string? Description,
    Guid? ParentLevelId,
    bool InheritsRoles,
    bool AllowsNesting,
    int DisplayOrder,
    MembershipRule MembershipRule = MembershipRule.AnyAncestor);
