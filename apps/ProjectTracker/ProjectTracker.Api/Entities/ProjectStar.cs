using GroundUp.Core.Entities;

namespace ProjectTracker.Api.Entities;

/// <summary>
/// A person's star on a project (GU-122), as Jira's: a personal mark that puts the project first in the sidebar and on
/// the Starred page. One per person and project; it goes with the project when the project is deleted.
/// </summary>
public sealed class ProjectStar : BaseEntity, ITenantEntity
{
    /// <summary>At most this many stars per person in an organization.</summary>
    public const int MaxPerPerson = 100;

    /// <summary>The person (the GroundUp user id).</summary>
    public Guid UserId { get; set; }

    /// <summary>The starred project.</summary>
    public Guid ProjectId { get; set; }

    /// <summary>When the person starred it (UTC); the Starred page shows the oldest first.</summary>
    public DateTime StarredAt { get; set; }

    // ITenantEntity
    public Guid TenantId { get; set; }
}
