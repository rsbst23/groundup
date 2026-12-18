using System.Net;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-92: the people of a scope (<c>GET /api/scopes/{levelKey}/{scopeId}/people</c>) on the host's teams: the
/// explicit Active members, as id and name, for anyone who may enter, and nothing for anyone else.
/// </summary>
[Collection("AuthFlow")]
public sealed class ScopePeopleApiTests : TeamAccessTestBase
{
    public ScopePeopleApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    private static string PeopleUrl(Guid teamId, string query = "") => $"/api/scopes/team/{teamId}/people{query}";

    private static List<string> Names(JsonElement data) => data.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("displayName").GetString()!).ToList();

    [Fact]
    public async Task People_AsAMember_TheExplicitMembersByName_WithoutEmail()
    {
        var org = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        var (zoeId, _) = await SeedOrganizationMemberAsync(org, "Zoe");
        await SeedTeamMembershipAsync(zoeId, org.TenantId, teamId);

        var response = await SendAsync(HttpMethod.Get, PeopleUrl(teamId), org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var body = await response.Content.ReadAsStringAsync();
        body.Should().NotContain("@example.com", "a person's email is never sent");
        var data = await DataAsync(response);
        Names(data).Should().Contain("Zoe");
        Names(data).Should().HaveCount(2, "the team's creator and Zoe");
        response.Headers.Should().ContainKey("X-Total-Count");
    }

    [Fact]
    public async Task People_LeavesOutTheOrganizationsMembersWhoAreNotInTheTeam_EvenWithItsImplicitRole()
    {
        var org = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        var viewerId = await SeedTeamRoleAsync(org, "Viewer", "gu92.items.read");
        await SetImplicitRoleAsync(org, teamId, viewerId);
        var (_, outsiderToken) = await SeedOrganizationMemberAsync(org, "Outsider");

        // The outsider may open the team through the implicit role, and sees its people, but is not one of them
        var response = await SendAsync(HttpMethod.Get, PeopleUrl(teamId), outsiderToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        Names(await DataAsync(response)).Should().NotContain("Outsider");
    }

    [Fact]
    public async Task People_SomeoneWhoMayNotEnter_NotFound_AndAnotherOrganizationToo()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        var (_, memberToken) = await SeedOrganizationMemberAsync(org, "NoTeam");

        var notInTeam = await SendAsync(HttpMethod.Get, PeopleUrl(teamId), memberToken);
        var otherOrg = await SendAsync(HttpMethod.Get, PeopleUrl(teamId), other.AdminToken);

        notInTeam.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorCodeAsync(notInTeam)).Should().Be(AuthErrorCodes.ScopeNotFound);
        otherOrg.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task People_SearchedByName_NotByEmail_AndPaged()
    {
        var org = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        foreach (var name in new[] { "Anna", "Annabel", "Bruno" })
        {
            var (userId, _) = await SeedOrganizationMemberAsync(org, name);
            await SeedTeamMembershipAsync(userId, org.TenantId, teamId);
        }

        var byName = Names(await DataAsync(await SendAsync(HttpMethod.Get, PeopleUrl(teamId, "?searchTerm=ann"), org.AdminToken)));
        var byEmail = Names(await DataAsync(await SendAsync(HttpMethod.Get, PeopleUrl(teamId, "?searchTerm=example.com"), org.AdminToken)));
        var page = await DataAsync(await SendAsync(HttpMethod.Get, PeopleUrl(teamId, "?pageNumber=2&pageSize=2"), org.AdminToken));

        byName.Should().Equal("Anna", "Annabel");
        byEmail.Should().BeEmpty();
        page.GetProperty("totalRecords").GetInt32().Should().Be(4);
        page.GetProperty("items").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task People_AnUnknownLevel_NotFound()
    {
        var org = await SeedOrganizationAsync();

        var response = await SendAsync(HttpMethod.Get, $"/api/scopes/nope/{org.TenantId}/people", org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
