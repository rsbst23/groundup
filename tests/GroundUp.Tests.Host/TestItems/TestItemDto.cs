namespace GroundUp.Tests.Host.TestItems;

/// <summary>A test item over HTTP; its kind as a name.</summary>
public class TestItemDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Code { get; set; }
    public int Count { get; set; }
    public long BigNumber { get; set; }
    public decimal Amount { get; set; }
    public double Weight { get; set; }
    public bool IsActive { get; set; }
    public string Kind { get; set; } = nameof(TestItemKind.Normal);
    public DateTime OccurredAt { get; set; }
    public DateOnly? DueOn { get; set; }
    public int? Discount { get; set; }
    public Guid? OwnerId { get; set; }
}