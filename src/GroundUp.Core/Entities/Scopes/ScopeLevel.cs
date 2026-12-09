using GroundUp.Core.Scopes;

namespace GroundUp.Core.Entities.Scopes;

/// <summary>
/// A kind of scope (System, Tenant, Workspace, or a level the application defines). Levels are
/// registered in code with <c>AddGroundUpScopes</c> and synced to this table at startup; scopes (each
/// tenant, each workspace) are rows of their own tables. Shared by settings, auth and later modules.
/// </summary>
public sealed class ScopeLevel : BaseEntity, IAuditable
{
    /// <summary>Stable key, unique and lower case (for example "system", "tenant", "workspace").</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Display name (for example "System", "Tenant", "Workspace").</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Optional description of this level.</summary>
    public string? Description { get; set; }

    /// <summary>The parent level. Null only for System, the one root level.</summary>
    public Guid? ParentLevelId { get; set; }

    /// <summary>Navigation to the parent level.</summary>
    public ScopeLevel? ParentLevel { get; set; }

    /// <summary>
    /// Whether roles held at the parent scope also count at a scope of this level (Tenant: yes;
    /// Workspace: no, access there is explicit).
    /// </summary>
    public bool InheritsRoles { get; set; }

    /// <summary>Whether a scope's parent may be a scope of the same level (a child tenant under a tenant).</summary>
    public bool AllowsNesting { get; set; }

    /// <summary>
    /// Who may become a member of a scope of this level, and what ends that membership (see
    /// <see cref="GroundUp.Core.Scopes.MembershipRule"/>). Ignored for System.
    /// </summary>
    public MembershipRule MembershipRule { get; set; }

    /// <summary>Display ordering for UI rendering.</summary>
    public int DisplayOrder { get; set; }

    /// <summary>Timestamp when the entity was created.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Identifier of the user who created the entity.</summary>
    public string? CreatedBy { get; set; }

    /// <summary>Timestamp when the entity was last updated.</summary>
    public DateTime? UpdatedAt { get; set; }

    /// <summary>Identifier of the user who last updated the entity.</summary>
    public string? UpdatedBy { get; set; }
}
