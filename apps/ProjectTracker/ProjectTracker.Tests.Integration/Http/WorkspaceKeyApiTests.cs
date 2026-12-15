using System.Net;
using System.Text.Json;
using FluentAssertions;
using ProjectTracker.Api.Services;
using ProjectTracker.Tests.Integration.Fixtures;

namespace ProjectTracker.Tests.Integration.Http;

/// <summary>
/// GU-117 task 5: a workspace's key (<c>/acme/projects/WEB</c>): stored in upper case, unique in its
/// organization, fixed once created, suggested from the name, found by the scope APIs, and the web
/// app's page words reserved as organization slugs.
/// </summary>
[Collection("Auth")]
public sealed class WorkspaceKeyApiTests : OrganizationApiTestBase
{
    public WorkspaceKeyApiTests(ProjectTrackerAuthFactory fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task Create_AKeyInLowerCase_StoredInUpperCase()
    {
        var org = await SeedOrganizationAsync();

        var created = await CreateAsync(org, "Web Store", "web");

        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        (await DataAsync(created)).GetProperty("key").GetString().Should().Be("WEB");
    }

    [Fact]
    public async Task Create_WithoutAKey_TheNamesSuggestion()
    {
        var org = await SeedOrganizationAsync();

        var created = await CreateAsync(org, "Mobile App", null);

        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        (await DataAsync(created)).GetProperty("key").GetString().Should().Be("MA");
    }

    [Fact]
    public async Task Create_AKeyTakenInTheOrganization_KeyTaken_ButFreeInAnother()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        (await CreateAsync(org, "First", "SAME")).StatusCode.Should().Be(HttpStatusCode.Created);

        var again = await CreateAsync(org, "Second", "same");
        var elsewhere = await CreateAsync(other, "Elsewhere", "SAME");

        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(again)).Should().Be(ProjectTrackerErrorCodes.KeyTaken);
        elsewhere.StatusCode.Should().Be(HttpStatusCode.Created, "keys are unique within an organization");
    }

    [Theory]
    [InlineData("A")]
    [InlineData("1WEB")]
    [InlineData("WEB-1")]
    [InlineData("ABCDEFGHIJK")]
    public async Task Create_AKeyOfTheWrongForm_BadRequest(string key)
    {
        var org = await SeedOrganizationAsync();

        var response = await CreateAsync(org, "Bad key", key);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Update_AnotherKey_KeyCannotChange_WithoutAKey_KeepsIt()
    {
        var org = await SeedOrganizationAsync();
        var created = await DataAsync(await CreateAsync(org, "Fixed", "FIX"));
        var id = created.GetProperty("id").GetGuid();

        var changed = await SendAsync(HttpMethod.Put, $"/api/workspaces/{id}", org.AdminToken, new { id, name = "Fixed", key = "NEW" });
        var renamed = await SendAsync(HttpMethod.Put, $"/api/workspaces/{id}", org.AdminToken, new { id, name = "Renamed" });

        changed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorCodeAsync(changed)).Should().Be(ProjectTrackerErrorCodes.KeyCannotChange);
        renamed.StatusCode.Should().Be(HttpStatusCode.OK, await renamed.Content.ReadAsStringAsync());
        (await DataAsync(renamed)).GetProperty("key").GetString().Should().Be("FIX");
    }

    [Fact]
    public async Task KeySuggestion_TheInitials_MadeUniqueWithANumber()
    {
        var org = await SeedOrganizationAsync();
        (await CreateAsync(org, "Web Store", "WS")).StatusCode.Should().Be(HttpStatusCode.Created);
        (await CreateAsync(org, "Web Shop", "WS2")).StatusCode.Should().Be(HttpStatusCode.Created);

        var response = await SendAsync(HttpMethod.Get, "/api/workspaces/key-suggestion?name=Web%20Site", org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await DataAsync(response)).GetString().Should().Be("WS3");
    }

    [Fact]
    public async Task Scopes_AWorkspaceFoundByItsKey_InTheChildrenSearchAndByResolve()
    {
        var org = await SeedOrganizationAsync();
        var id = (await DataAsync(await CreateAsync(org, $"Findable {org.Suffix}", "FINDME"))).GetProperty("id").GetGuid();

        var children = await SendAsync(HttpMethod.Get, $"/api/scopes/tenant/{org.TenantId}/children?level=workspace&SearchTerm=findme", org.AdminToken);
        var resolved = await SendAsync(HttpMethod.Get, $"/api/scopes/resolve?tenant=org-{org.Suffix}&level=workspace&key=findme", org.AdminToken);

        children.StatusCode.Should().Be(HttpStatusCode.OK, await children.Content.ReadAsStringAsync());
        var item = (await DataAsync(children)).GetProperty("items").EnumerateArray().Single();
        item.GetProperty("scopeId").GetGuid().Should().Be(id);
        item.GetProperty("key").GetString().Should().Be("FINDME");
        resolved.StatusCode.Should().Be(HttpStatusCode.OK, await resolved.Content.ReadAsStringAsync());
        (await DataAsync(resolved)).GetProperty("scope").GetProperty("scopeId").GetGuid().Should().Be(id);
    }

    [Fact]
    public async Task CreateOrganization_NamedLikeAPage_GetsTheNextSlug()
    {
        var org = await SeedOrganizationAsync();

        var response = await SendAsync(HttpMethod.Post, "/auth/organizations", org.AdminToken, new { organizationName = "Projects" });

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        (await BodyAsync(response)).GetProperty("slug").GetString().Should().MatchRegex("^projects-[0-9]+$");
    }

    private Task<HttpResponseMessage> CreateAsync(Organization org, string name, string? key)
        => SendAsync(HttpMethod.Post, "/api/workspaces", org.AdminToken, new { name, key });
}
