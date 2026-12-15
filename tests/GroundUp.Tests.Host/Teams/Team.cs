using GroundUp.Core.Entities;

namespace GroundUp.Tests.Host.Teams;

public class Team : BaseEntity, ITenantEntity, IAuditable
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>The team's key for addresses (GU-117), upper case, unique in its tenant; optional in the test host.</summary>
    public string? Key { get; set; }

    // ITenantEntity
    public Guid TenantId { get; set; }

    // IAuditable
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
