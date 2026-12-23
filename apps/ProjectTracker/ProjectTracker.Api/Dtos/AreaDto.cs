namespace ProjectTracker.Api.Dtos;

/// <summary>
/// An area of a project (GU-40). The server sets <see cref="ProjectId"/> and, on reads, <see cref="MayAddIssues"/>;
/// a request's values for them are ignored. <see cref="Order"/> left out on create puts the area last.
/// </summary>
public sealed class AreaDto
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }

    /// <summary>The area it is inside, or null at the top.</summary>
    public Guid? ParentId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Its place among the areas with the same parent, from 0.</summary>
    public int? Order { get; set; }

    /// <summary>Reads only: whether the caller may create issues in it (the issue form's Area picker).</summary>
    public bool MayAddIssues { get; set; }
}
