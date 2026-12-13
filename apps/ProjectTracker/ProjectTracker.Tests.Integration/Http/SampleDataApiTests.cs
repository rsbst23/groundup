using System.Net;
using System.Text.Json;
using FluentAssertions;
using ProjectTracker.Api.Data;
using ProjectTracker.Tests.Integration.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace ProjectTracker.Tests.Integration.Http;

/// <summary>
/// GU-92: the sample's customers, orders and todo items over HTTP, tenant-scoped, with real
/// permissions (orders need <c>orders.*</c>; a Tenant Admin holds them), validators and filters.
/// </summary>
[Collection("Auth")]
public sealed class SampleDataApiTests : OrganizationApiTestBase
{
    public SampleDataApiTests(ProjectTrackerAuthFactory fixture) : base(fixture)
    {
    }

    // ── Tenant isolation ───────────────────────────────────────────────

    [Fact]
    public async Task Customers_CreatedInOneOrganization_InvisibleInAnother()
    {
        var a = await SeedOrganizationAsync();
        var b = await SeedOrganizationAsync();
        var id = await CreateCustomerAsync(a, $"Acme {a.Suffix}");

        (await ListAsync("/api/customers", a, $"Filters[Name]=Acme {a.Suffix}")).Should().Be(1);
        (await ListAsync("/api/customers", b, $"Filters[Name]=Acme {a.Suffix}")).Should().Be(0);
        (await SendAsync(HttpMethod.Get, $"/api/customers/{id}", b.AdminToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Put, $"/api/customers/{id}", b.AdminToken, Customer("Taken over")))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Delete, $"/api/customers/{id}", b.AdminToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Get, $"/api/customers/{id}", a.AdminToken)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Orders_CreatedInOneOrganization_InvisibleInAnother()
    {
        var a = await SeedOrganizationAsync();
        var b = await SeedOrganizationAsync();
        var customerId = await CreateCustomerAsync(a, "Orders Inc");
        var orderId = await CreateOrderAsync(a, customerId, total: 120);

        (await ListAsync("/api/orders", a, $"Filters[CustomerId]={customerId}")).Should().Be(1);
        (await ListAsync("/api/orders", b, $"Filters[CustomerId]={customerId}")).Should().Be(0);
        (await SendAsync(HttpMethod.Get, $"/api/orders/{orderId}", b.AdminToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Put, $"/api/orders/{orderId}", b.AdminToken, OrderChange("Shipped")))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Delete, $"/api/orders/{orderId}", b.AdminToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var own = await SendAsync(HttpMethod.Get, $"/api/orders/{orderId}", a.AdminToken);
        own.StatusCode.Should().Be(HttpStatusCode.OK);
        (await DataAsync(own)).GetProperty("customer").GetProperty("name").GetString().Should().Be("Orders Inc");
    }

    [Fact]
    public async Task TodoItems_CreatedInOneOrganization_InvisibleInAnother()
    {
        var a = await SeedOrganizationAsync();
        var b = await SeedOrganizationAsync();
        var id = await CreateTodoAsync(a, $"Call {a.Suffix}");

        (await ListAsync("/api/todoitems", b, $"Filters[Title]=Call {a.Suffix}")).Should().Be(0);
        (await SendAsync(HttpMethod.Get, $"/api/todoitems/{id}", b.AdminToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Delete, $"/api/todoitems/{id}", b.AdminToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Order_CustomerOfAnotherOrganization_FieldErrorOnCustomerId()
    {
        var a = await SeedOrganizationAsync();
        var b = await SeedOrganizationAsync();
        var customerOfA = await CreateCustomerAsync(a, "Not yours");

        var response = await SendAsync(HttpMethod.Post, "/api/orders", b.AdminToken, NewOrder(customerOfA, 10));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var fieldError = (await BodyAsync(response)).GetProperty("fieldErrors").EnumerateArray().Should().ContainSingle().Subject;
        fieldError.GetProperty("field").GetString().Should().Be("customerId");
        fieldError.GetProperty("code").GetString().Should().Be("CustomerNotFound");
    }

    [Fact]
    public async Task List_NoOrganization_TenantRequired()
    {
        var userId = await SeedUserAsync($"kc-nowhere-{Guid.NewGuid():N}", $"nowhere-{Guid.NewGuid():N}@example.com");

        var response = await SendAsync(HttpMethod.Get, "/api/customers", Fixture.GenerateTestToken(userId));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorCodeAsync(response)).Should().Be("TENANT_REQUIRED");
    }

    // ── Rules ──────────────────────────────────────────────────────────

    [Fact]
    public async Task DeleteCustomer_WithOrders_ConflictUntilTheOrdersAreGone()
    {
        var org = await SeedOrganizationAsync();
        var customerId = await CreateCustomerAsync(org, "Busy Ltd");
        var orderId = await CreateOrderAsync(org, customerId, total: 5);

        var refused = await SendAsync(HttpMethod.Delete, $"/api/customers/{customerId}", org.AdminToken);
        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(refused)).Should().Be("CONFLICT");

        (await SendAsync(HttpMethod.Delete, $"/api/orders/{orderId}", org.AdminToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(HttpMethod.Delete, $"/api/customers/{customerId}", org.AdminToken)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeleteTodoItem_SoftDelete_HiddenButKept()
    {
        var org = await SeedOrganizationAsync();
        var id = await CreateTodoAsync(org, "Soon gone");

        (await SendAsync(HttpMethod.Delete, $"/api/todoitems/{id}", org.AdminToken)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await SendAsync(HttpMethod.Get, $"/api/todoitems/{id}", org.AdminToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ListAsync("/api/todoitems", org, "Filters[Title]=Soon gone")).Should().Be(0);
        await using var sample = CreateSampleContext();
        var row = await sample.TodoItems.IgnoreQueryFilters().SingleAsync(t => t.Id == id);
        row.IsDeleted.Should().BeTrue();
        row.DeletedAt.Should().NotBeNull();
        row.TenantId.Should().Be(org.TenantId);
    }

    [Fact]
    public async Task CreateCustomer_InvalidEmail_FieldErrorUnderEmail()
    {
        var org = await SeedOrganizationAsync();

        var response = await SendAsync(HttpMethod.Post, "/api/customers", org.AdminToken, new { name = "Acme", email = "not-an-email" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await BodyAsync(response);
        body.GetProperty("errorCode").GetString().Should().Be("VALIDATION_FAILED");
        var fieldError = body.GetProperty("fieldErrors").EnumerateArray().Should().ContainSingle().Subject;
        fieldError.GetProperty("field").GetString().Should().Be("email");
        fieldError.GetProperty("code").GetString().Should().Be("EmailValidator");
    }

    // ── Paging and filters over HTTP ───────────────────────────────────

    [Fact]
    public async Task List_PageSizeOver100_CappedInTheHeader()
    {
        var org = await SeedOrganizationAsync();
        await CreateTodoAsync(org, "One");

        var response = await SendAsync(HttpMethod.Get, "/api/todoitems?PageSize=200", org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.GetValues("X-Page-Size").Should().Equal("100");
        response.Headers.GetValues("X-Total-Count").Should().Equal("1");
    }

    [Fact]
    public async Task ListOrders_EachFilterKind_BindsFromTheQueryString()
    {
        var org = await SeedOrganizationAsync();
        var acme = await CreateCustomerAsync(org, "Acme");
        var low = await CreateOrderAsync(org, acme, total: 10, priority: "Low", isUrgent: false);
        var high = await CreateOrderAsync(org, acme, total: 100, priority: "High", isUrgent: true);
        var critical = await CreateOrderAsync(org, acme, total: 1000, priority: "Critical", isUrgent: true);
        (await SendAsync(HttpMethod.Put, $"/api/orders/{high}", org.AdminToken, OrderChange("Shipped", total: 100, priority: "High", isUrgent: true)))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        (await IdsAsync(org, "Filters[Status]=Shipped")).Should().Equal(high);
        (await IdsAsync(org, "ContainsFilters[Status]=hip")).Should().Equal(high);
        (await IdsAsync(org, "MinFilters[Total]=50&MaxFilters[Total]=500")).Should().Equal(high);
        (await IdsAsync(org, "Filters[IsUrgent]=true")).Should().BeEquivalentTo([high, critical]);
        (await IdsAsync(org, "MultiValueFilters[Priority]=Low&MultiValueFilters[Priority]=Critical")).Should().BeEquivalentTo([low, critical]);
        (await IdsAsync(org, "SortBy=Total desc")).Should().Equal(critical, high, low);
    }

    // ── Helpers ────────────────────────────────────────────────────────

    private static object Customer(string name) => new { name, email = "orders@example.com", phone = "555-0100" };

    private static object NewOrder(Guid customerId, decimal total, string priority = "Normal", bool isUrgent = false) => new
    {
        customerId,
        orderDate = new DateTime(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc),
        total,
        itemCount = 1,
        isUrgent,
        priority,
        shippingWeight = 1.0,
        trackingNumber = 1L,
    };

    private static object OrderChange(string status, decimal total = 1, string priority = "Normal", bool isUrgent = false) => new
    {
        status, total, itemCount = 1, isUrgent, priority, shippingWeight = 1.0, trackingNumber = 1L,
    };

    private async Task<Guid> CreateCustomerAsync(Organization org, string name)
        => await CreatedIdAsync(await SendAsync(HttpMethod.Post, "/api/customers", org.AdminToken, Customer(name)));

    private async Task<Guid> CreateTodoAsync(Organization org, string title)
        => await CreatedIdAsync(await SendAsync(HttpMethod.Post, "/api/todoitems", org.AdminToken, new { title }));

    private async Task<Guid> CreateOrderAsync(Organization org, Guid customerId, decimal total, string priority = "Normal", bool isUrgent = false)
        => await CreatedIdAsync(await SendAsync(HttpMethod.Post, "/api/orders", org.AdminToken, NewOrder(customerId, total, priority, isUrgent)));

    private static async Task<Guid> CreatedIdAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("id").GetGuid();
    }

    private async Task<int> ListAsync(string path, Organization org, string query)
    {
        var response = await SendAsync(HttpMethod.Get, $"{path}?{query}", org.AdminToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("totalRecords").GetInt32();
    }

    private async Task<List<Guid>> IdsAsync(Organization org, string query)
    {
        var response = await SendAsync(HttpMethod.Get, $"/api/orders?{query}", org.AdminToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();
    }

    private ProjectTrackerDbContext CreateSampleContext()
        => new(new DbContextOptionsBuilder<ProjectTrackerDbContext>().UseNpgsql(Fixture.ConnectionString).Options);
}
