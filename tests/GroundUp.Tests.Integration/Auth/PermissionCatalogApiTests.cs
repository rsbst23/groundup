using System.Net;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Tests.Host.Permissions;
using GroundUp.Auth.Core.Entities;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-97d: the paged permission catalogue (<c>GET /api/permissions</c>) and its modules, against Postgres.
/// Each test uses its own module name, so the shared catalogue of other tests does not interfere.
/// </summary>
[Collection("AuthFlow")]
public sealed class PermissionCatalogApiTests : AdminApiTestBase
{
    public PermissionCatalogApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    /// <summary>A module with three permissions: zeta (with a description), alpha and mid.</summary>
    private async Task<(Organization Org, string Module)> SeedAsync()
    {
        var org = await SeedOrganizationAsync();
        var module = $"cat{org.Suffix}";
        await using var context = Fixture.CreateAuthDbContext();
        context.Permissions.AddRange(
            new Permission { Key = $"{module}.zeta", Name = "Zeta thing", Module = module, Description = "Needle in the description" },
            new Permission { Key = $"{module}.alpha", Name = "Alpha thing", Module = module },
            new Permission { Key = $"{module}.mid", Name = "Mid thing", Module = module });
        await context.SaveChangesAsync();
        return (org, module);
    }

    private async Task<List<JsonElement>> ItemsAsync(Organization org, string query)
    {
        var response = await SendAsync(HttpMethod.Get, $"/api/permissions?{query}", org.AdminToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await DataAsync(response)).GetProperty("items").EnumerateArray().ToList();
    }

    private static List<string> Keys(IEnumerable<JsonElement> items) => items.Select(i => i.GetProperty("key").GetString()!).ToList();

    [Fact]
    public async Task ModuleFilter_ByKeyUnlessSorted()
    {
        var (org, module) = await SeedAsync();

        Keys(await ItemsAsync(org, $"filters[module]={module}")).Should().Equal($"{module}.alpha", $"{module}.mid", $"{module}.zeta");
    }

    [Fact]
    public async Task SortByNameAndKey()
    {
        var (org, module) = await SeedAsync();

        Keys(await ItemsAsync(org, $"filters[module]={module}&sortBy=name%20desc"))
            .Should().Equal($"{module}.zeta", $"{module}.mid", $"{module}.alpha");
        Keys(await ItemsAsync(org, $"filters[module]={module}&sortBy=key%20desc"))
            .Should().Equal($"{module}.zeta", $"{module}.mid", $"{module}.alpha");
    }

    [Fact]
    public async Task Search_NameKeyAndDescription()
    {
        var (org, module) = await SeedAsync();

        Keys(await ItemsAsync(org, $"filters[module]={module}&searchTerm=needle%20in%20the")).Should().Equal($"{module}.zeta");
        Keys(await ItemsAsync(org, $"searchTerm={module}.MID")).Should().Equal($"{module}.mid");
        Keys(await ItemsAsync(org, $"filters[module]={module}&searchTerm=ALPHA%20THING")).Should().Equal($"{module}.alpha");
    }

    [Fact]
    public async Task Paging_WithHeaders()
    {
        var (org, module) = await SeedAsync();

        var response = await SendAsync(HttpMethod.Get, $"/api/permissions?filters[module]={module}&pageSize=2&pageNumber=2", org.AdminToken);

        response.Headers.GetValues("X-Total-Count").Single().Should().Be("3");
        Keys((await DataAsync(response)).GetProperty("items").EnumerateArray()).Should().Equal($"{module}.zeta");
    }

    [Fact]
    public async Task SystemOnlyKeys_NeverListed()
    {
        var (org, _) = await SeedAsync();
        foreach (var key in TestHostPermissions.SystemOnlyKeys)
        {
            await EnsurePermissionAsync(key);
        }

        // The search finds the key's module, so the test sees it would be listed if it were not hidden
        var keys = Keys(await ItemsAsync(org, "searchTerm=platform.&pageSize=100"));

        keys.Should().NotContain(TestHostPermissions.SystemOnlyKeys);
    }

    [Fact]
    public async Task Modules_SortedWithoutSystemOnlyOnlyModules()
    {
        var (org, module) = await SeedAsync();

        var response = await SendAsync(HttpMethod.Get, "/api/permissions/modules", org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var modules = (await DataAsync(response)).EnumerateArray().Select(m => m.GetString()).ToList();
        modules.Should().Contain(module).And.OnlyHaveUniqueItems();
        modules.Should().BeInAscendingOrder(StringComparer.Ordinal);
    }

    [Fact]
    public async Task PlainMember_Forbidden()
    {
        var (org, _) = await SeedAsync();

        (await SendAsync(HttpMethod.Get, "/api/permissions/modules", org.MemberToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Get, "/api/permissions/resources", org.MemberToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // ── Resource, access level and related permissions (GU-118) ──

    /// <summary>A module with a read, an update and a delete of one resource, and a read of another.</summary>
    private async Task<(Organization Org, string Module)> SeedTypedAsync()
    {
        var org = await SeedOrganizationAsync();
        var module = $"typ{org.Suffix}";
        await using var context = Fixture.CreateAuthDbContext();
        context.Permissions.AddRange(
            new Permission { Key = $"{module}.items.read", Name = "Read items", Module = module, Resource = "items", AccessLevel = GroundUp.Auth.Core.Enums.PermissionAccessLevel.Read },
            new Permission { Key = $"{module}.items.update", Name = "Update items", Module = module, Resource = "items", AccessLevel = GroundUp.Auth.Core.Enums.PermissionAccessLevel.Write, Requires = [$"{module}.items.read"] },
            new Permission { Key = $"{module}.items.delete", Name = "Delete items", Module = module, Resource = "items", AccessLevel = GroundUp.Auth.Core.Enums.PermissionAccessLevel.Write, Requires = [$"{module}.items.read"] },
            new Permission { Key = $"{module}.owners.read", Name = "Read owners", Module = module, Resource = "owners", AccessLevel = GroundUp.Auth.Core.Enums.PermissionAccessLevel.Read });
        await context.SaveChangesAsync();
        return (org, module);
    }

    [Fact]
    public async Task Catalog_ReturnsResourceAccessLevelAndRequires()
    {
        var (org, module) = await SeedTypedAsync();

        var items = await ItemsAsync(org, $"filters[module]={module}");

        var update = items.Single(i => i.GetProperty("key").GetString() == $"{module}.items.update");
        update.GetProperty("resource").GetString().Should().Be("items");
        update.GetProperty("accessLevel").GetInt32().Should().Be(1, "Write is 1 on the wire, as PermissionEffect is");
        update.GetProperty("requires").EnumerateArray().Select(r => r.GetString()).Should().Equal($"{module}.items.read");
        items.Single(i => i.GetProperty("key").GetString() == $"{module}.items.read").GetProperty("requires").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Catalog_DefaultOrder_ByModuleResourceLevelThenKey()
    {
        var (org, module) = await SeedTypedAsync();

        Keys(await ItemsAsync(org, $"filters[module]={module}")).Should().Equal(
            $"{module}.items.read", $"{module}.items.delete", $"{module}.items.update", $"{module}.owners.read");
    }

    [Fact]
    public async Task Catalog_FilterByResource()
    {
        var (org, module) = await SeedTypedAsync();

        Keys(await ItemsAsync(org, $"filters[module]={module}&filters[resource]=owners")).Should().Equal($"{module}.owners.read");
    }

    [Theory]
    [InlineData("Read", 2)]
    [InlineData("Write", 2)]
    [InlineData("PermissionsManagement", 0)]
    [InlineData("1", 2)]
    public async Task Catalog_FilterByAccessLevel_ByNameOrNumber(string level, int expected)
    {
        var (org, module) = await SeedTypedAsync();

        (await ItemsAsync(org, $"filters[module]={module}&filters[accessLevel]={level}")).Should().HaveCount(expected);
    }

    [Fact]
    public async Task Catalog_FilterBySeveralKeys_ForTheEditorsAddThese()
    {
        var (org, module) = await SeedTypedAsync();

        var keys = Keys(await ItemsAsync(org,
            $"multiValueFilters[key]={module}.items.read&multiValueFilters[key]={module}.owners.read&multiValueFilters[key]={module}.nothing.here"));

        keys.Should().BeEquivalentTo($"{module}.items.read", $"{module}.owners.read");
    }

    [Fact]
    public async Task Catalog_SortByResourceAndAccessLevel()
    {
        var (org, module) = await SeedTypedAsync();

        Keys(await ItemsAsync(org, $"filters[module]={module}&sortBy=resource%20desc,key"))
            .Should().Equal($"{module}.owners.read", $"{module}.items.delete", $"{module}.items.read", $"{module}.items.update");
        Keys(await ItemsAsync(org, $"filters[module]={module}&sortBy=accessLevel%20desc,key"))
            .Should().Equal($"{module}.items.delete", $"{module}.items.update", $"{module}.items.read", $"{module}.owners.read");
    }

    [Fact]
    public async Task Resources_OfAModule_SortedAndDistinct()
    {
        var (org, module) = await SeedTypedAsync();

        var response = await SendAsync(HttpMethod.Get, $"/api/permissions/resources?module={module}", org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await DataAsync(response)).EnumerateArray().Select(r => r.GetString()).Should().Equal("items", "owners");
    }

    [Fact]
    public async Task Resources_NoModule_ListsAllWithoutSystemOnlyOnes()
    {
        var (org, _) = await SeedTypedAsync();
        await EnsurePermissionAsync(TestHostPermissions.SystemOnlyKey);

        var response = await SendAsync(HttpMethod.Get, "/api/permissions/resources", org.AdminToken);

        var resources = (await DataAsync(response)).EnumerateArray().Select(r => r.GetString()).ToList();
        resources.Should().Contain("items").And.OnlyHaveUniqueItems();
        resources.Should().BeInAscendingOrder(StringComparer.Ordinal);
    }
}
