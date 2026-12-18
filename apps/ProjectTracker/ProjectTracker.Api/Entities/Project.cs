using GroundUp.Core.Entities;

namespace ProjectTracker.Api.Entities;

public class Project : BaseEntity, ITenantEntity, IAuditable
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>
    /// The project's key for addresses (GU-117, <c>/acme/projects/WEB</c>): 2 to 10 characters, A to Z
    /// and 0 to 9, starting with a letter, upper case, unique in its organization. It can change: the old key stays in <see cref="ProjectKey"/>, keeps working in addresses and cannot be taken by another project (GU-113).
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Who in the organization can open the project (GU-113): Private by default.</summary>
    public ProjectAccessLevel AccessLevel { get; set; }

    /// <summary>The highest issue number the project has given (GU-92); the next issue gets one more. Never goes down.</summary>
    public int LastIssueNumber { get; set; }

    // ITenantEntity
    public Guid TenantId { get; set; }

    // IAuditable
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
