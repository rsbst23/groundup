using GroundUp.Tests.Host.Data;
using GroundUp.Tests.Host.TestItems;
using FluentAssertions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Tests.Integration.Fixtures;

namespace GroundUp.Tests.Integration.Filtering;

/// <summary>
/// Integration tests for filtering, sorting, and paging across all supported data types.
/// Uses Testcontainers with real Postgres — each test gets its own isolated database.
/// </summary>
[Collection("Postgres")]
public sealed class TestItemFilteringTests
{
    private readonly PostgresFixture _fixture;

    public TestItemFilteringTests(PostgresFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// Creates a seeded context and repository pair for a single test.
    /// Each call creates a unique database for full test isolation.
    /// </summary>
    private (HostDbContext Context, TestItemRepository Repository) CreateSeededRepository()
    {
        var context = _fixture.CreateContext();
        TestItemTestData.Seed(context);
        var repository = new TestItemRepository(context, new TenantContextOf(TestItemTestData.TenantId));
        return (context, repository);
    }

    #region Exact Match (Filters)

    [Fact]
    public async Task Filter_ByStatus_String_ReturnsMatchingItems()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            Filters = new Dictionary<string, string> { ["Code"] = "Shipped" },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Items.Should().HaveCount(3);
        result.Data.Items.Should().OnlyContain(o => o.Code == "Shipped");
    }

    [Fact]
    public async Task Filter_ByItemCount_Int_ReturnsMatchingItems()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            Filters = new Dictionary<string, string> { ["Count"] = "5" },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Items.Should().HaveCount(1);
        result.Data.Items.Single().Name.Should().Be("ORD-005");
    }

    [Fact]
    public async Task Filter_ByIsUrgent_Bool_ReturnsMatchingItems()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            Filters = new Dictionary<string, string> { ["IsActive"] = "true" },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Items.Should().HaveCount(5);
        result.Data.Items.Should().OnlyContain(o => o.IsActive);
    }

    [Fact]
    public async Task Filter_ByPriority_Enum_ReturnsMatchingItems()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            Filters = new Dictionary<string, string> { ["Kind"] = "High" },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Items.Should().HaveCount(2);
        result.Data.Items.Select(o => o.Name).Should()
            .BeEquivalentTo(new[] { "ORD-004", "ORD-008" });
    }

    [Fact]
    public async Task Filter_ByOwnerId_Guid_ReturnsMatchingItems()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            Filters = new Dictionary<string, string>
            {
                ["OwnerId"] = TestItemTestData.OwnerA.ToString()
            },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Items.Should().HaveCount(5);
        result.Data.Items.Should().OnlyContain(o => o.OwnerId == TestItemTestData.OwnerA);
    }

    #endregion

    #region Contains (ContainsFilters)

    [Fact]
    public async Task Filter_Contains_Code_ReturnsMatchingItems()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            ContainsFilters = new Dictionary<string, string> { ["Name"] = "005" },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Items.Should().HaveCount(1);
        result.Data.Items.Single().Name.Should().Be("ORD-005");
    }

    #endregion

    #region StartsWith (StartsWithFilters)

    [Fact]
    public async Task Filter_StartsWith_Code_ReturnsMatchingItems()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            StartsWithFilters = new Dictionary<string, string> { ["Name"] = "ORD-00" },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        // ORD-001 through ORD-009 start with "ORD-00", ORD-010 does not
        result.Data!.Items.Should().HaveCount(9);
        result.Data.Items.Should().OnlyContain(o => o.Name.StartsWith("ORD-00"));
    }

    #endregion

    #region Range (MinFilters / MaxFilters)

    [Fact]
    public async Task Filter_Range_Total_Decimal_MinAndMax()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            MinFilters = new Dictionary<string, string> { ["Amount"] = "100" },
            MaxFilters = new Dictionary<string, string> { ["Amount"] = "1000" },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        // Items with Amount between 100 and 1000: 150, 500, 800, 250, 400 = 5 items
        result.Data!.Items.Should().HaveCount(5);
        result.Data.Items.Should().OnlyContain(o => o.Amount >= 100m && o.Amount <= 1000m);
    }

    [Fact]
    public async Task Filter_Range_Total_Decimal_MinOnly()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            MinFilters = new Dictionary<string, string> { ["Amount"] = "2000" },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        // Items with Amount >= 2000: 3000, 5000 = 2 items
        result.Data!.Items.Should().HaveCount(2);
        result.Data.Items.Should().OnlyContain(o => o.Amount >= 2000m);
    }

    [Fact]
    public async Task Filter_Range_Total_Decimal_MaxOnly()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            MaxFilters = new Dictionary<string, string> { ["Amount"] = "100" },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        // Items with Amount <= 100: 75, 50 = 2 items
        result.Data!.Items.Should().HaveCount(2);
        result.Data.Items.Should().OnlyContain(o => o.Amount <= 100m);
    }

    [Fact]
    public async Task Filter_Range_ItemCount_Int()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            MinFilters = new Dictionary<string, string> { ["Count"] = "3" },
            MaxFilters = new Dictionary<string, string> { ["Count"] = "7" },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        // Count 3,4,5,6,7 = 5 items
        result.Data!.Items.Should().HaveCount(5);
        result.Data.Items.Should().OnlyContain(o => o.Count >= 3 && o.Count <= 7);
    }

    [Fact]
    public async Task Filter_Range_ShippingWeight_Double()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            MinFilters = new Dictionary<string, string> { ["Weight"] = "5.0" },
            MaxFilters = new Dictionary<string, string> { ["Weight"] = "15.0" },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        // Weight 5.0, 8.0, 10.0, 12.0, 15.0 = 5 items
        result.Data!.Items.Should().HaveCount(5);
        result.Data.Items.Should().OnlyContain(o => o.Weight >= 5.0 && o.Weight <= 15.0);
    }

    [Fact]
    public async Task Filter_Range_TrackingNumber_Long()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            MinFilters = new Dictionary<string, string> { ["BigNumber"] = "1000000003" },
            MaxFilters = new Dictionary<string, string> { ["BigNumber"] = "1000000007" },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        // BigNumber 3..7 = 5 items
        result.Data!.Items.Should().HaveCount(5);
        result.Data.Items.Should().OnlyContain(o =>
            o.BigNumber >= 1000000003 && o.BigNumber <= 1000000007);
    }

    #endregion

    #region Date Range

    [Fact]
    public async Task Filter_DateRange_OccurredAt_DateTime()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        // Npgsql requires UTC-aware DateTime for timestamp with time zone columns.
        // Use ISO 8601 with Z suffix so DateTime.Parse produces DateTimeKind.Utc.
        var filterParams = new FilterParams
        {
            MinFilters = new Dictionary<string, string> { ["OccurredAt"] = "2026-03-01T00:00:00Z" },
            MaxFilters = new Dictionary<string, string> { ["OccurredAt"] = "2026-06-30T23:59:59Z" },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        // March 5, April 20, May 1, June 15 = 4 items
        result.Data!.Items.Should().HaveCount(4);
        result.Data.Items.Should().OnlyContain(o =>
            o.OccurredAt >= new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)
            && o.OccurredAt <= new DateTime(2026, 6, 30, 23, 59, 59, DateTimeKind.Utc));
    }

    [Fact]
    public async Task Filter_DateRange_ShipDate_DateOnly_Nullable()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            MinFilters = new Dictionary<string, string> { ["DueOn"] = "2026-02-01" },
            MaxFilters = new Dictionary<string, string> { ["DueOn"] = "2026-08-01" },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        // ShipDates in range: Feb 12, Mar 10, Jun 18, Jul 15 = 4 items
        // (null ShipDates are excluded by the HasValue check in BuildRangePredicate)
        result.Data!.Items.Should().HaveCount(4);
        result.Data.Items.Should().OnlyContain(o => o.DueOn.HasValue);
    }

    #endregion

    #region Nullable Range

    [Fact]
    public async Task Filter_Range_DiscountPercent_NullableInt()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            MinFilters = new Dictionary<string, string> { ["Discount"] = "10" },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        // Discount >= 10: 10, 15, 20, 25, 10 = 5 items (nulls excluded)
        result.Data!.Items.Should().HaveCount(5);
        result.Data.Items.Should().OnlyContain(o => o.Discount.HasValue && o.Discount >= 10);
    }

    #endregion

    #region Multi-Value (MultiValueFilters)

    [Fact]
    public async Task Filter_MultiValue_Status_String()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            MultiValueFilters = new Dictionary<string, List<string>>
            {
                ["Code"] = new() { "Shipped", "Delivered" }
            },
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        // Shipped: ORD-002, ORD-006, ORD-009 = 3; Delivered: ORD-003, ORD-007, ORD-010 = 3; total = 6
        result.Data!.Items.Should().HaveCount(6);
        result.Data.Items.Should().OnlyContain(o => o.Code == "Shipped" || o.Code == "Delivered");
    }

    #endregion

    #region Search (SearchTerm)

    [Fact]
    public async Task Filter_SearchTerm_MatchesAcrossStringProperties()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            SearchTerm = "005",
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        // "005" matches Name "ORD-005"
        result.Data!.Items.Should().HaveCount(1);
        result.Data.Items.Single().Name.Should().Be("ORD-005");
    }

    #endregion

    #region Sorting

    [Fact]
    public async Task Sort_ByTotal_Ascending()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            SortBy = "Amount",
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Items.Should().HaveCount(10);
        result.Data.Items.Select(o => o.Amount).Should().BeInAscendingOrder();
    }

    [Fact]
    public async Task Sort_ByTotal_Descending()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            SortBy = "Amount desc",
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Items.Should().HaveCount(10);
        result.Data.Items.Select(o => o.Amount).Should().BeInDescendingOrder();
    }

    [Fact]
    public async Task Sort_ByOccurredAt_Ascending()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            SortBy = "OccurredAt",
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Items.Should().HaveCount(10);
        result.Data.Items.Select(o => o.OccurredAt).Should().BeInAscendingOrder();
    }

    [Fact]
    public async Task Sort_MultiColumn_StatusThenTotal()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            SortBy = "Code, Amount desc",
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        var items = result.Data!.Items;
        items.Should().HaveCount(10);

        // Verify primary sort by Code ascending
        items.Select(o => o.Code).Should().BeInAscendingOrder();

        // Verify secondary sort: within each status group, Amount should be descending
        var statusGroups = items.GroupBy(o => o.Code);
        foreach (var group in statusGroups)
        {
            group.Select(o => o.Amount).Should().BeInDescendingOrder(
                because: $"items within status '{group.Key}' should be sorted by Amount descending");
        }
    }

    [Fact]
    public async Task Sort_ByItemCount_Int()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            SortBy = "Count",
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Items.Should().HaveCount(10);
        result.Data.Items.Select(o => o.Count).Should().BeInAscendingOrder();
    }

    [Fact]
    public async Task Sort_ByIsUrgent_Bool()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            SortBy = "IsActive",
            PageSize = 100
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Items.Should().HaveCount(10);
        // false (0) comes before true (1) in ascending order
        var urgentFlags = result.Data.Items.Select(o => o.IsActive).ToList();
        urgentFlags.Should().BeInAscendingOrder();
    }

    #endregion

    #region Paging

    [Fact]
    public async Task Paging_ReturnsCorrectPage()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            SortBy = "Name",
            PageNumber = 2,
            PageSize = 3
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Items.Should().HaveCount(3);
        result.Data.TotalRecords.Should().Be(10);
        result.Data.PageNumber.Should().Be(2);
        result.Data.PageSize.Should().Be(3);
        result.Data.TotalPages.Should().Be(4); // ceil(10/3) = 4

        // Page 2 with sort by Name should be ORD-004, ORD-005, ORD-006
        result.Data.Items.Select(o => o.Name).Should()
            .ContainInOrder("ORD-004", "ORD-005", "ORD-006");
    }

    [Fact]
    public async Task Paging_TotalRecordsReflectsFilteredCount()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            Filters = new Dictionary<string, string> { ["Code"] = "Shipped" },
            SortBy = "Name",
            PageNumber = 1,
            PageSize = 2
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Items.Should().HaveCount(2);
        result.Data.TotalRecords.Should().Be(3); // 3 Shipped items total
        result.Data.TotalPages.Should().Be(2); // ceil(3/2) = 2
    }

    #endregion

    #region Combined

    [Fact]
    public async Task Filter_And_Sort_And_Page_Combined()
    {
        // Arrange
        var (context, repo) = CreateSeededRepository();
        using var _ = context;
        var filterParams = new FilterParams
        {
            Filters = new Dictionary<string, string> { ["Code"] = "Shipped" },
            SortBy = "Amount",
            PageNumber = 1,
            PageSize = 2
        };

        // Act
        var result = await repo.GetAllAsync(filterParams);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.TotalRecords.Should().Be(3); // 3 Shipped items
        result.Data.Items.Should().HaveCount(2); // Page size = 2
        result.Data.Items.Should().OnlyContain(o => o.Code == "Shipped");
        result.Data.Items.Select(o => o.Amount).Should().BeInAscendingOrder();

        // Shipped items sorted by Amount asc: 75 (ORD-002), 3000 (ORD-006), 5000 (ORD-009)
        // Page 1 of 2 should be the first two
        result.Data.Items[0].Amount.Should().Be(75.00m);
        result.Data.Items[1].Amount.Should().Be(3000.00m);
    }

    #endregion

    private sealed class TenantContextOf(Guid tenantId) : ITenantContext
    {
        public Guid TenantId { get; } = tenantId;
    }
}
