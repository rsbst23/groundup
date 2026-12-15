using GroundUp.Core.Entities;

namespace ProjectTracker.Api.Entities;

public class Workspace : BaseEntity, ITenantEntity, IAuditable
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>
    /// The workspace's key for addresses (GU-117, <c>/acme/projects/WEB</c>): 2 to 10 characters, A to Z
    /// and 0 to 9, starting with a letter, upper case, unique in its organization, fixed once created.
    /// </summary>
    public string Key { get; set; } = string.Empty;

    // ITenantEntity
    public Guid TenantId { get; set; }

    // IAuditable
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
