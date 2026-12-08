using System.Net;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Entities;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-105 task 10b through the sample app: <c>GET /api/scopes/levels</c> and
/// <c>GET /api/scopes/{levelKey}/{scopeId}/children</c>, limited to the caller's reach.
/// </summary>
[Collection("AuthFlow")]
public sealed class ScopesApiTests : AdminApiTestBase
{
    public ScopesApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task Levels_ListsTheRegisteredLevels_SignedInOnly()
    {
        var org = await SeedOrganizationAsync();

        var levels = await DataAsync(await SendAsync(HttpMethod.Get, "/api/scopes/levels", org.MemberToken));
        var anonymous = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/api/scopes/levels"));

        levels.EnumerateArray().Select(l => l.GetProperty("key").GetString()).Should().Contain(["system", "tenant", "workspace"]);
        var workspace = levels.EnumerateArray().Single(l => l.GetProperty("key").GetString() == "workspace");
        workspace.GetProperty("inheritsRoles").GetBoolean().Should().BeFalse();
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Children_TenantAdmin_EveryWorkspace_MemberOnlyTheirs()
    {
        var org = await SeedOrganizationAsync();
        var first = await CreateWorkspaceAsync(org.AdminToken, $"Alpha {org.Suffix}");
        var second = await CreateWorkspaceAsync(org.AdminToken, $"Beta {org.Suffix}");
        await AddWorkspaceMemberAsync(org, first);
        var url = $"/api/scopes/tenant/{org.TenantId}/children?level=workspace&pageSize=50";

        var asAdmin = await DataAsync(await SendAsync(HttpMethod.Get, url, org.AdminToken));
        var asMember = await DataAsync(await SendAsync(HttpMethod.Get, url, org.MemberToken));

        Ids(asAdmin).Should().BeEquivalentTo([first, second]);
        Ids(asMember).Should().Equal(first);
    }

    [Fact]
    public async Task Children_SeveralLevelsUnderTheParent_LevelMustBeNamed()
    {
        // Tenant nests (child tenants) and has workspaces under it
        var org = await SeedOrganizationAsync();

        var response = await SendAsync(HttpMethod.Get, $"/api/scopes/tenant/{org.TenantId}/children", org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Children_OfSystem_SystemAdminSeesTheOrganizations_OthersOnlyTheirOwn()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        var systemToken = await SystemAdminTokenAsync();
        // The shared database holds many organizations: search for these two by their suffix
        string Url(string suffix) => $"/api/scopes/system/{ScopeIds.System}/children?pageSize=100&searchTerm={suffix}";

        var mine = Ids(await DataAsync(await SendAsync(HttpMethod.Get, Url(org.Suffix), systemToken)));
        var theirs = Ids(await DataAsync(await SendAsync(HttpMethod.Get, Url(other.Suffix), systemToken)));
        var asMember = Ids(await DataAsync(await SendAsync(HttpMethod.Get, Url(org.Suffix), org.MemberToken)));
        var otherAsMember = Ids(await DataAsync(await SendAsync(HttpMethod.Get, Url(other.Suffix), org.MemberToken)));

        mine.Should().Equal(org.TenantId);
        theirs.Should().Equal(other.TenantId);
        asMember.Should().Equal(org.TenantId);
        otherAsMember.Should().BeEmpty();
    }

    [Fact]
    public async Task Children_UnknownParentOrLevel_NotFoundOrBadRequest()
    {
        var org = await SeedOrganizationAsync();

        (await SendAsync(HttpMethod.Get, $"/api/scopes/tenant/{Guid.NewGuid()}/children?level=workspace", org.AdminToken))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Get, $"/api/scopes/tenant/{org.TenantId}/children?level=system", org.AdminToken))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ── Helpers ───────────────────────────────────────────────────

    private static List<Guid> Ids(System.Text.Json.JsonElement page)
        => page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("scopeId").GetGuid()).ToList();

    private async Task<Guid> CreateWorkspaceAsync(string token, string name)
    {
        var response = await SendAsync(HttpMethod.Post, "/api/workspaces", token, new { name });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("id").GetGuid();
    }

    private async Task AddWorkspaceMemberAsync(Organization org, Guid workspaceId)
    {
        var token = Fixture.GenerateTestToken(
            org.AdminId, org.TenantId, additionalClaims: [new System.Security.Claims.Claim("scp", $"workspace:{workspaceId}")]);
        (await SendAsync(HttpMethod.Post, "/api/members", token, new { userId = org.MemberId }))
            .StatusCode.Should().Be(HttpStatusCode.Created);
    }

    private async Task<string> SystemAdminTokenAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var userId = await SeedUserAsync($"kc-sysd-{suffix}", $"sysd-{suffix}@example.com");
        await using var context = Fixture.CreateAuthDbContext();
        var systemAdminId = await context.Set<Role>()
            .Where(r => r.IsBuiltIn && r.Name == AuthRoleNames.SystemAdmin)
            .Select(r => r.Id)
            .SingleAsync();
        context.Memberships.Add(TestLevels.Membership(userId, ScopeIds.System));
        context.Set<UserRole>().Add(TestLevels.Assignment(userId, systemAdminId, ScopeIds.System));
        await context.SaveChangesAsync();
        return Fixture.GenerateTestToken(userId);
    }
}
