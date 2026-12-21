using System.Net;
using FluentAssertions;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-92B Requirement 2.2: the members lists filter on the nested <c>User.Email</c> and <c>User.DisplayName</c>,
/// and the scope's people can be asked for by id (the names a filter chip shows), over HTTP.
/// </summary>
[Collection("AuthFlow")]
public sealed class MemberListFiltersApiTests : AdminApiTestBase
{
    public MemberListFiltersApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task Members_EmailContains_ReturnsOnlyThatMember()
    {
        var org = await SeedOrganizationAsync();

        var ids = await UserIdsAsync($"/api/members?pageSize=50&containsFilters[email]=amember-{org.Suffix}", org.AdminToken);

        ids.Should().Equal(org.MemberId);
    }

    [Fact]
    public async Task Members_SeveralEmails_ReturnsEither()
    {
        var org = await SeedOrganizationAsync();

        var ids = await UserIdsAsync(
            $"/api/members?pageSize=50&multiValueFilters[email]=aadmin-{org.Suffix}@example.com&multiValueFilters[email]=AMEMBER-{org.Suffix}@EXAMPLE.COM",
            org.AdminToken);

        ids.Should().BeEquivalentTo([org.AdminId, org.MemberId]);
    }

    [Fact]
    public async Task Members_DisplayNameContains_ReturnsTheMatches()
    {
        var org = await SeedOrganizationAsync();
        var named = await SeedUserAsync($"kc-named-{org.Suffix}", $"named-{org.Suffix}@example.com", $"Zed {org.Suffix}");
        await SeedMembershipAsync(named, org.TenantId);

        var ids = await UserIdsAsync($"/api/members?pageSize=50&containsFilters[displayName]=zed {org.Suffix}", org.AdminToken);

        ids.Should().Equal(named);
    }

    [Fact]
    public async Task RoleMembers_EmailContains_ReturnsOnlyThatMember()
    {
        var org = await SeedOrganizationAsync();

        var ids = await UserIdsAsync(
            $"/api/roles/{org.AdminRoleId}/members?pageSize=50&containsFilters[email]=aadmin-{org.Suffix}", org.AdminToken);

        ids.Should().Equal(org.AdminId);
    }

    [Fact]
    public async Task People_ByIds_ReturnsThoseMembersOnly()
    {
        var org = await SeedOrganizationAsync();

        var response = await SendAsync(
            HttpMethod.Get,
            $"/api/scopes/tenant/{org.TenantId}/people?pageSize=20&multiValueFilters[userId]={org.MemberId}&multiValueFilters[userId]={Guid.NewGuid()}",
            org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var items = (await DataAsync(response)).GetProperty("items").EnumerateArray().ToList();
        items.Select(i => Guid.Parse(i.GetProperty("userId").GetString()!)).Should().Equal(org.MemberId);
    }

    private async Task<List<Guid>> UserIdsAsync(string url, string token)
    {
        var response = await SendAsync(HttpMethod.Get, url, token);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("items").EnumerateArray()
            .Select(i => Guid.Parse(i.GetProperty("userId").GetString()!))
            .ToList();
    }
}
