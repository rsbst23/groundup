using GroundUp.Core.Entities;

namespace GroundUp.Tests.Host.TestItems;

/// <summary>
/// The host's test entity (GU-115): tenant-scoped, audited and soft-deletable, with a property of each
/// type the filters handle, so the framework's repository, filtering, paging and soft delete tests
/// need no application entity.
/// </summary>
public class TestItem : BaseEntity, ITenantEntity, IAuditable, ISoftDeletable
{
    public string Name { get; set; } = string.Empty;
    public string? Code { get; set; }
    public int Count { get; set; }
    public long BigNumber { get; set; }
    public decimal Amount { get; set; }
    public double Weight { get; set; }
    public bool IsActive { get; set; }
    public TestItemKind Kind { get; set; } = TestItemKind.Normal;
    public DateTime OccurredAt { get; set; }
    public DateOnly? DueOn { get; set; }
    public int? Discount { get; set; }
    public Guid? OwnerId { get; set; }

    public Guid TenantId { get; set; }

    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public string? DeletedBy { get; set; }
}