using GroundUp.Core.Entities;

namespace ProjectTracker.Api.Entities;

/// <summary>
/// A piece of work in a project (GU-92). Its key, <c>WEB-12</c>, is the project's current key and
/// <see cref="Number"/>; the key is not stored, so it follows the project's key when that changes.
/// </summary>
public class Issue : BaseEntity, ITenantEntity, IAuditable, ISoftDeletable
{
    /// <summary>The project the issue is in.</summary>
    public Guid ProjectId { get; set; }

    /// <summary>The project, when loaded.</summary>
    public Project? Project { get; set; }

    /// <summary>The area of the project the issue is in, or none (GU-40); who may see and change it follows the area's grants.</summary>
    public Guid? AreaId { get; set; }

    /// <summary>The area, when loaded.</summary>
    public Area? Area { get; set; }

    /// <summary>Counts up per project from 1 and is never reused, even after a delete (<see cref="Entities.Project.LastIssueNumber"/>).</summary>
    public int Number { get; set; }

    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public IssueType Type { get; set; }
    public IssueStatus Status { get; set; }
    public IssuePriority Priority { get; set; } = IssuePriority.Medium;

    /// <summary>An Active explicit member of the project when set.</summary>
    public Guid? AssigneeId { get; set; }

    /// <summary>The assignee's name when they were assigned, so lists need no lookup and a former member still shows.</summary>
    public string? AssigneeName { get; set; }

    /// <summary>Who created the issue; set by the server.</summary>
    public Guid ReporterId { get; set; }

    /// <summary>The reporter's name when the issue was created.</summary>
    public string ReporterName { get; set; } = string.Empty;

    /// <summary>Hours, one decimal place.</summary>
    public decimal? EstimateHours { get; set; }

    public int? StoryPoints { get; set; }
    public DateOnly? DueDate { get; set; }
    public bool IsFlagged { get; set; }

    // ITenantEntity
    public Guid TenantId { get; set; }

    // IAuditable
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    // ISoftDeletable
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public string? DeletedBy { get; set; }
}
