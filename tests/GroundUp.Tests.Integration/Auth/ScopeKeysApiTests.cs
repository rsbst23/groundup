using System.Net;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Core.Scopes;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-117 task 1: every API that returns scopes carries each scope's key (an organization's slug, a
/// team's key), so a client can build addresses such as <c>/acme/projects/WEB</c>. System and scopes
/// without a key have none.
/// </summary>
[Collection("AuthFlow")]
public sealed class ScopeKeysApiTests : TeamAccessTestBase
{
    public ScopeKeysApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task Children_EachTeamsKey_NullForATeamWithout()
    {
        var org = await SeedOrganizationAsync();
        var keyed = await CreateTeamAsync(org, $"Keyed {org.Suffix}", "KEYED");
        var plain = await CreateTeamAsync(org, $"Plain {org.Suffix}");

        var response = await SendAsync(HttpMethod.Get, $"/api/scopes/tenant/{org.TenantId}/children?level=team", org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var items = (await DataAsync(response)).GetProperty("items").EnumerateArray().ToList();
        items.Single(i => i.GetProperty("scopeId").GetGuid() == keyed).GetProperty("key").GetString().Should().Be("KEYED");
        items.Single(i => i.GetProperty("scopeId").GetGuid() == plain).GetProperty("key").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task TreeAndSearch_TheOrganizationsSlugAndTheTeamsKey()
    {
        var org = await SeedOrganizationAsync();
        var team = await CreateTeamAsync(org, $"Findable {org.Suffix}", "FIND");

        var tree = await NodesAsync(await SendAsync(HttpMethod.Get, "/api/scopes/tree", org.AdminToken));
        var found = await NodesAsync(await SendAsync(HttpMethod.Get, $"/api/scopes/tree/search?q={Uri.EscapeDataString($"Findable {org.Suffix}")}", org.AdminToken));

        tree.Single(n => n.GetProperty("scopeId").GetGuid() == org.TenantId).GetProperty("key").GetString().Should().Be(Slug(org));
        tree.Single(n => n.GetProperty("levelKey").GetString() == ScopeLevelKeys.System).GetProperty("key").ValueKind.Should().Be(JsonValueKind.Null);
        found.Single(n => n.GetProperty("scopeId").GetGuid() == team).GetProperty("key").GetString().Should().Be("FIND");
        found.Single(n => n.GetProperty("scopeId").GetGuid() == org.TenantId).GetProperty("key").GetString().Should().Be(Slug(org));
    }

    [Fact]
    public async Task Me_InATeam_TheScopesKeyAndEachKeyAbove()
    {
        var org = await SeedOrganizationAsync();
        var team = await CreateTeamAsync(org, $"Mine {org.Suffix}", "MINE");

        var response = await SendInTeamAsync(HttpMethod.Get, "/auth/me", org.AdminToken, team);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var scope = (await BodyAsync(response)).GetProperty("scope");
        scope.GetProperty("key").GetString().Should().Be("MINE");
        scope.GetProperty("chain").EnumerateArray().Select(n => n.GetProperty("key").GetString()).Should().Equal(Slug(org), null);
    }

    private static string Slug(Organization org) => $"admin-org-{org.Suffix}";

    private static async Task<List<JsonElement>> NodesAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).EnumerateArray().ToList();
    }
}
