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

    [Fact]
    public async Task Tree_Member_TheirScopesWithThePathAbove_GreyWhereTheyMayNotEnter()
    {
        // Task 13: the member is in the tenant and one of its two workspaces
        var org = await SeedOrganizationAsync();
        var first = await CreateWorkspaceAsync(org.AdminToken, $"Alpha {org.Suffix}");
        var second = await CreateWorkspaceAsync(org.AdminToken, $"Beta {org.Suffix}");
        await AddWorkspaceMemberAsync(org, first);

        var nodes = (await DataAsync(await SendAsync(HttpMethod.Get, "/api/scopes/tree", org.MemberToken))).EnumerateArray().ToList();

        nodes.Select(n => n.GetProperty("scopeId").GetGuid()).Should().Equal(ScopeIds.System, org.TenantId, first);
        nodes.Select(n => n.GetProperty("canEnter").GetBoolean()).Should().Equal(false, true, true);
        var workspace = nodes[2];
        workspace.GetProperty("levelKey").GetString().Should().Be("workspace");
        workspace.GetProperty("parentLevelKey").GetString().Should().Be("tenant");
        workspace.GetProperty("parentScopeId").GetGuid().Should().Be(org.TenantId);
        nodes.Should().NotContain(n => n.GetProperty("scopeId").GetGuid() == second);
    }

    [Fact]
    public async Task Tree_SystemAdmin_StartsAtSystem()
    {
        var token = await SystemAdminTokenAsync();

        var nodes = (await DataAsync(await SendAsync(HttpMethod.Get, "/api/scopes/tree", token))).EnumerateArray().ToList();

        nodes.Should().ContainSingle(n => n.GetProperty("scopeId").GetGuid() == ScopeIds.System && n.GetProperty("canEnter").GetBoolean());
    }

    [Fact]
    public async Task Search_ScopesTheCallerMayEnter_WithThePathAbove()
    {
        var org = await SeedOrganizationAsync();
        var first = await CreateWorkspaceAsync(org.AdminToken, $"Alpha {org.Suffix}");
        var second = await CreateWorkspaceAsync(org.AdminToken, $"Beta {org.Suffix}");
        await AddWorkspaceMemberAsync(org, first);

        var memberAlpha = await SearchIdsAsync($"Alpha {org.Suffix}", org.MemberToken);
        var memberBeta = await SearchIdsAsync($"Beta {org.Suffix}", org.MemberToken);
        var adminBeta = await SearchIdsAsync($"Beta {org.Suffix}", org.AdminToken);

        var memberOrg = await SearchIdsAsync($"Admin Org {org.Suffix}", org.MemberToken);
        var otherOrg = await SearchIdsAsync($"Admin Org {org.Suffix}", (await SeedOrganizationAsync()).MemberToken);

        memberAlpha.Should().Equal(ScopeIds.System, org.TenantId, first);
        memberBeta.Should().BeEmpty();
        adminBeta.Should().Equal(ScopeIds.System, org.TenantId, second);
        memberOrg.Should().Equal(ScopeIds.System, org.TenantId);
        otherOrg.Should().BeEmpty();
    }

    [Fact]
    public async Task Search_TooShortOrSignedOut_BadRequestOrUnauthorized()
    {
        var org = await SeedOrganizationAsync();

        (await SendAsync(HttpMethod.Get, "/api/scopes/tree/search?q=a", org.MemberToken)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/api/scopes/tree/search?q=abc")))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_IsSystemAdmin_ReadFromTheDatabase_EvenInATenantlessSession()
    {
        // A tenantless (System) token carries no role claims, so the flag cannot come from the token
        var org = await SeedOrganizationAsync();
        var systemToken = await SystemAdminTokenAsync();

        var systemMe = await DataOrBodyAsync(await SendAsync(HttpMethod.Get, "/auth/me", systemToken));
        var memberMe = await DataOrBodyAsync(await SendAsync(HttpMethod.Get, "/auth/me", org.AdminToken));

        systemMe.GetProperty("isSystemAdmin").GetBoolean().Should().BeTrue();
        systemMe.GetProperty("roles").GetArrayLength().Should().Be(0);
        memberMe.GetProperty("isSystemAdmin").GetBoolean().Should().BeFalse();
    }

    // ── Helpers ───────────────────────────────────────────────────

    /// <summary>The response's JSON: <c>/auth/me</c> answers a plain object, not an OperationResult.</summary>
    private static async Task<System.Text.Json.JsonElement> DataOrBodyAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    }

    private async Task<List<Guid>> SearchIdsAsync(string term, string token)
        => (await DataAsync(await SendAsync(HttpMethod.Get, $"/api/scopes/tree/search?q={Uri.EscapeDataString(term)}", token)))
            .EnumerateArray().Select(n => n.GetProperty("scopeId").GetGuid()).ToList();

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
