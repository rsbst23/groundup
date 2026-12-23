using GroundUp.Core.Entities;

namespace GroundUp.Tests.Host.Documents;

/// <summary>A document in a team (GU-40): the test host's secured record, in one folder or none.</summary>
public class Document : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }

    public Guid TeamId { get; set; }

    public Guid? FolderId { get; set; }

    public string Title { get; set; } = string.Empty;
}
