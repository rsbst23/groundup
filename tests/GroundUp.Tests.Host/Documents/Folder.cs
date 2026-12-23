using GroundUp.Core.Entities;

namespace GroundUp.Tests.Host.Documents;

/// <summary>A folder in a team (GU-40): the test host's container for object-level security, nested.</summary>
public class Folder : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }

    public Guid TeamId { get; set; }

    public Guid? ParentId { get; set; }

    public string Name { get; set; } = string.Empty;
}
