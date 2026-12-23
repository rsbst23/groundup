using ProjectTracker.Api.Entities;

namespace ProjectTracker.Api.Dtos;

/// <summary>
/// An issue (GU-92). The server sets <see cref="ProjectId"/>, <see cref="Number"/>, <see cref="Key"/>, the
/// names, the reporter and the dates; a request's values for them are ignored.
/// </summary>
public class IssueDto
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    /// <summary>The project's name; set on reads only. Sorts and filters as <c>projectName</c> (GU-92D).</summary>
    public string? ProjectName { get; set; }
    public int Number { get; set; }

    /// <summary>The project's area the issue is in, or none (GU-40). Moving it needs the update permission in the new area.</summary>
    public Guid? AreaId { get; set; }

    /// <summary>The area's name; set on reads only.</summary>
    public string? AreaName { get; set; }

    /// <summary><c>WEB-12</c>, with the project's current key.</summary>
    public string? Key { get; set; }

    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>Left out on create it is Task; left out on update it stays.</summary>
    public IssueType? Type { get; set; }

    /// <summary>Left out on create it is To Do; left out on update it stays.</summary>
    public IssueStatus? Status { get; set; }

    /// <summary>Left out on create it is Medium; left out on update it stays.</summary>
    public IssuePriority? Priority { get; set; }

    /// <summary>An Active explicit member of the project, or none.</summary>
    public Guid? AssigneeId { get; set; }

    public string? AssigneeName { get; set; }
    public Guid ReporterId { get; set; }
    public string? ReporterName { get; set; }
    public decimal? EstimateHours { get; set; }
    public int? StoryPoints { get; set; }
    public DateOnly? DueDate { get; set; }
    public bool IsFlagged { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
