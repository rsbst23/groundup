using GroundUp.Core.Entities;

namespace ProjectTracker.Api.Entities;

/// <summary>
/// A part of a project that holds issues (GU-40): Frontend, Backend › Payments. Areas nest; each is a container of
/// object-level security, so a role can be given a policy on an area and the areas inside it ("Developer has
/// <i>Issue worker</i> on Backend"). An issue sits in one area or none.
/// </summary>
public sealed class Area : BaseEntity, ITenantEntity
{
    /// <summary>The longest name (the column's length).</summary>
    public const int NameMaxLength = 100;

    /// <summary>The project the area is in; it never changes.</summary>
    public Guid ProjectId { get; set; }

    /// <summary>The area it is inside, or null at the top of the project.</summary>
    public Guid? ParentId { get; set; }

    /// <summary>Unique among the areas with the same parent.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Its place among the areas with the same parent, from 0.</summary>
    public int Order { get; set; }

    // ITenantEntity
    public Guid TenantId { get; set; }
}
