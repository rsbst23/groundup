using System.Net;
using FluentAssertions;
using GroundUp.Tests.Host.TestItems;
using GroundUp.Tests.Integration.Auth;

namespace GroundUp.Tests.Integration.Filtering;

/// <summary>
/// GU-92B Requirement 1: an empty filter value means "no value", end to end. The query string's empty
/// values (<c>filters[f]=</c>, an empty <c>multiValueFilters[f]=</c>) must survive ASP.NET's model binding
/// (as null or an empty string) and reach <c>ExpressionHelper</c>, so "unassigned" can be asked for over HTTP.
/// Runs on the test host's <c>/api/test-items</c>, which filters by property path (no field map).
/// </summary>
[Collection("AuthFlow")]
public sealed class EmptyFilterValueHttpTests : AdminApiTestBase
{
    private static readonly Guid Owner = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");

    public EmptyFilterValueHttpTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task MultiValue_EmptyValueAlone_MatchesTheRowsWithNoValue()
    {
        var org = await SeedItemsAsync();

        var names = await NamesAsync(org, "multiValueFilters[OwnerId]=");

        names.Should().BeEquivalentTo("no-owner", "no-owner-2");
    }

    [Fact]
    public async Task MultiValue_EmptyValueAndAnId_MatchesEither()
    {
        var org = await SeedItemsAsync();

        var names = await NamesAsync(org, $"multiValueFilters[OwnerId]=&multiValueFilters[OwnerId]={Owner}");

        names.Should().BeEquivalentTo("no-owner", "no-owner-2", "owned");
    }

    [Fact]
    public async Task Exact_EmptyValue_MatchesTheRowsWithNoValue()
    {
        var org = await SeedItemsAsync();

        var names = await NamesAsync(org, "filters[Code]=");

        names.Should().BeEquivalentTo("no-owner", "owned");
    }

    [Fact]
    public async Task MultiValue_EmptyValueOnANonNullableField_MatchesNothing()
    {
        var org = await SeedItemsAsync();

        var names = await NamesAsync(org, "multiValueFilters[Count]=");

        names.Should().BeEmpty();
    }

    [Fact]
    public async Task Contains_EmptyValue_IsIgnored()
    {
        var org = await SeedItemsAsync();

        var names = await NamesAsync(org, "containsFilters[Code]=");

        names.Should().HaveCount(4);
    }

    /// <summary>
    /// Four items of a new organization: no owner and no code; no owner and a code; an owner and an empty
    /// code; another owner and a code.
    /// </summary>
    private async Task<Organization> SeedItemsAsync()
    {
        var org = await SeedOrganizationAsync();
        await using var context = Fixture.CreateAppDbContext();
        context.Set<TestItem>().AddRange(
            Item(org.TenantId, "no-owner", ownerId: null, code: null),
            Item(org.TenantId, "no-owner-2", ownerId: null, code: "X"),
            Item(org.TenantId, "owned", ownerId: Owner, code: ""),
            Item(org.TenantId, "other", ownerId: Guid.NewGuid(), code: "Y"));
        await context.SaveChangesAsync();
        return org;
    }

    private static TestItem Item(Guid tenantId, string name, Guid? ownerId, string? code) => new()
    {
        Name = name,
        OwnerId = ownerId,
        Code = code,
        TenantId = tenantId,
        OccurredAt = DateTime.UtcNow,
        CreatedAt = DateTime.UtcNow
    };

    private async Task<List<string>> NamesAsync(Organization org, string query)
    {
        var response = await SendAsync(HttpMethod.Get, $"/api/test-items?pageSize=100&{query}", org.AdminToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var data = await DataAsync(response);
        return data.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString()!).ToList();
    }
}
