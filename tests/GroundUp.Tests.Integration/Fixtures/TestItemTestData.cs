using GroundUp.Tests.Host.Data;
using GroundUp.Tests.Host.TestItems;

namespace GroundUp.Tests.Integration.Fixtures;

/// <summary>
/// Seeds deterministic test items for the filtering, sorting and paging tests (GU-115: on the test host).
/// Ten items with varied values across every supported data type, owned by two owner ids.
/// </summary>
public static class TestItemTestData
{
    public static readonly Guid OwnerA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    public static readonly Guid OwnerB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    /// <summary>The organization the items belong to (they are tenant-scoped).</summary>
    public static readonly Guid TenantId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    public static void Seed(HostDbContext context)
    {

        var items = new List<TestItem>
        {
            new()
            {
                Name = "ORD-001",
                OwnerId = OwnerA,
                OccurredAt = new DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc),
                Amount = 150.00m,
                Code = "Pending",
                Count = 1,
                IsActive = false,
                Kind = TestItemKind.Low,
                Weight = 0.5,
                BigNumber = 1000000001,
                DueOn = null,
                Discount = null,
                CreatedAt = DateTime.UtcNow
            },
            new()
            {
                Name = "ORD-002",
                OwnerId = OwnerA,
                OccurredAt = new DateTime(2026, 2, 10, 0, 0, 0, DateTimeKind.Utc),
                Amount = 75.00m,
                Code = "Shipped",
                Count = 2,
                IsActive = true,
                Kind = TestItemKind.Normal,
                Weight = 2.0,
                BigNumber = 1000000002,
                DueOn = new DateOnly(2026, 2, 12),
                Discount = 5,
                CreatedAt = DateTime.UtcNow
            },
            new()
            {
                Name = "ORD-003",
                OwnerId = OwnerB,
                OccurredAt = new DateTime(2026, 3, 5, 0, 0, 0, DateTimeKind.Utc),
                Amount = 500.00m,
                Code = "Delivered",
                Count = 3,
                IsActive = false,
                Kind = TestItemKind.Normal,
                Weight = 5.0,
                BigNumber = 1000000003,
                DueOn = new DateOnly(2026, 3, 10),
                Discount = 10,
                CreatedAt = DateTime.UtcNow
            },
            new()
            {
                Name = "ORD-004",
                OwnerId = OwnerB,
                OccurredAt = new DateTime(2026, 4, 20, 0, 0, 0, DateTimeKind.Utc),
                Amount = 1200.00m,
                Code = "Pending",
                Count = 4,
                IsActive = true,
                Kind = TestItemKind.High,
                Weight = 8.0,
                BigNumber = 1000000004,
                DueOn = null,
                Discount = null,
                CreatedAt = DateTime.UtcNow
            },
            new()
            {
                Name = "ORD-005",
                OwnerId = OwnerA,
                OccurredAt = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc),
                Amount = 50.00m,
                Code = "Cancelled",
                Count = 5,
                IsActive = false,
                Kind = TestItemKind.Low,
                Weight = 1.0,
                BigNumber = 1000000005,
                DueOn = null,
                Discount = 15,
                CreatedAt = DateTime.UtcNow
            },
            new()
            {
                Name = "ORD-006",
                OwnerId = OwnerA,
                OccurredAt = new DateTime(2026, 6, 15, 0, 0, 0, DateTimeKind.Utc),
                Amount = 3000.00m,
                Code = "Shipped",
                Count = 6,
                IsActive = true,
                Kind = TestItemKind.Critical,
                Weight = 12.0,
                BigNumber = 1000000006,
                DueOn = new DateOnly(2026, 6, 18),
                Discount = 20,
                CreatedAt = DateTime.UtcNow
            },
            new()
            {
                Name = "ORD-007",
                OwnerId = OwnerB,
                OccurredAt = new DateTime(2026, 7, 10, 0, 0, 0, DateTimeKind.Utc),
                Amount = 800.00m,
                Code = "Delivered",
                Count = 7,
                IsActive = false,
                Kind = TestItemKind.Normal,
                Weight = 10.0,
                BigNumber = 1000000007,
                DueOn = new DateOnly(2026, 7, 15),
                Discount = null,
                CreatedAt = DateTime.UtcNow
            },
            new()
            {
                Name = "ORD-008",
                OwnerId = OwnerB,
                OccurredAt = new DateTime(2026, 8, 25, 0, 0, 0, DateTimeKind.Utc),
                Amount = 250.00m,
                Code = "Pending",
                Count = 8,
                IsActive = true,
                Kind = TestItemKind.High,
                Weight = 15.0,
                BigNumber = 1000000008,
                DueOn = null,
                Discount = 25,
                CreatedAt = DateTime.UtcNow
            },
            new()
            {
                Name = "ORD-009",
                OwnerId = OwnerA,
                OccurredAt = new DateTime(2026, 9, 12, 0, 0, 0, DateTimeKind.Utc),
                Amount = 5000.00m,
                Code = "Shipped",
                Count = 9,
                IsActive = false,
                Kind = TestItemKind.Critical,
                Weight = 20.0,
                BigNumber = 1000000009,
                DueOn = new DateOnly(2026, 9, 14),
                Discount = 10,
                CreatedAt = DateTime.UtcNow
            },
            new()
            {
                Name = "ORD-010",
                OwnerId = OwnerB,
                OccurredAt = new DateTime(2026, 10, 30, 0, 0, 0, DateTimeKind.Utc),
                Amount = 400.00m,
                Code = "Delivered",
                Count = 10,
                IsActive = true,
                Kind = TestItemKind.Normal,
                Weight = 25.0,
                BigNumber = 1000000010,
                DueOn = new DateOnly(2026, 11, 2),
                Discount = null,
                CreatedAt = DateTime.UtcNow
            }
        };

        items.ForEach(o => o.TenantId = TenantId);
        context.TestItems.AddRange(items);
        context.SaveChanges();
    }
}
