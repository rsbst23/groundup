using System.Net;
using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-105 task 13 through the sample app: <c>GET /api/members/candidates</c> and
/// <c>POST /api/members/bulk</c> at a workspace (membership rule AnyAncestor).
/// </summary>
[Collection("AuthFlow")]
public sealed class MembersBulkApiTests : AdminApiTestBase
{
    public MembersBulkApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task Candidates_AtAWorkspace_TenantMembersNotYetHere_WithWhereTheyAreAMember()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        var workspace = await CreateWorkspaceAsync(org, $"Bulk {org.Suffix}");

        var items = await CandidatesAsync(org, workspace);

        // The admin created the workspace and is a member there already; the other organization's people never qualify
        var member = items.Should().ContainSingle(i => i.GetProperty("userId").GetGuid() == org.MemberId).Subject;
        member.GetProperty("memberOfLevelKey").GetString().Should().Be("tenant");
        member.GetProperty("memberOfScopeId").GetGuid().Should().Be(org.TenantId);
        items.Should().NotContain(i => i.GetProperty("userId").GetGuid() == org.AdminId);
        items.Should().NotContain(i => i.GetProperty("userId").GetGuid() == other.MemberId);
    }

    [Fact]
    public async Task Bulk_AddsThoseWhoMeetTheRule_ReportsTheOthers()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        var workspace = await CreateWorkspaceAsync(org, $"Bulk {org.Suffix}");

        var response = await SendAsync(
            HttpMethod.Post, "/api/members/bulk", WorkspaceToken(org, workspace), new { userIds = new[] { org.MemberId, other.MemberId } });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var outcomes = (await DataAsync(response)).EnumerateArray().ToList();
        outcomes.Select(o => o.GetProperty("added").GetBoolean()).Should().Equal(true, false);
        outcomes[1].GetProperty("errorCode").GetString().Should().Be(AuthErrorCodes.NotAMember);
        (await CandidatesAsync(org, workspace)).Should().NotContain(i => i.GetProperty("userId").GetGuid() == org.MemberId);
    }

    [Fact]
    public async Task Bulk_WithARole_GivesItAtTheWorkspace()
    {
        var org = await SeedOrganizationAsync();
        var workspace = await CreateWorkspaceAsync(org, $"Bulk {org.Suffix}");
        Guid workspaceAdminId;
        Guid workspaceLevelId;
        await using (var context = Fixture.CreateAuthDbContext())
        {
            // The auth context has no level table: the built-in Workspace Admin names the level
            var workspaceAdmin = await context.Set<Role>()
                .Where(r => r.IsBuiltIn && r.Name == AuthRoleNames.AdminOf("Workspace"))
                .Select(r => new { r.Id, r.AssignableLevelId })
                .SingleAsync();
            workspaceAdminId = workspaceAdmin.Id;
            workspaceLevelId = workspaceAdmin.AssignableLevelId;
        }

        var response = await SendAsync(
            HttpMethod.Post, "/api/members/bulk", WorkspaceToken(org, workspace),
            new { userIds = new[] { org.MemberId }, roleId = workspaceAdminId });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var outcome = (await DataAsync(response)).EnumerateArray().Single();
        outcome.GetProperty("roleGiven").GetBoolean().Should().BeTrue(outcome.ToString());
        await using var verify = Fixture.CreateAuthDbContext();
        var rows = await verify.Set<UserRole>().AsNoTracking().Where(ur => ur.UserId == org.MemberId).ToListAsync();
        // Stored at the workspace's own level (it was the Tenant level before this task's fix)
        rows.Should().Contain(r => r.RoleId == workspaceAdminId && r.LevelId == workspaceLevelId && r.ScopeId == workspace);
    }

    [Fact]
    public async Task Bulk_NoPeopleOrAtTheTopLevel_BadRequest()
    {
        var org = await SeedOrganizationAsync();
        var workspace = await CreateWorkspaceAsync(org, $"Bulk {org.Suffix}");

        (await SendAsync(HttpMethod.Post, "/api/members/bulk", WorkspaceToken(org, workspace), new { userIds = Array.Empty<Guid>() }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await SendAsync(HttpMethod.Post, "/api/members/bulk", org.AdminToken, new { userIds = new[] { org.MemberId } }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AdminAbove_NotAMemberOfTheWorkspace_CannotReadButCanAddThemselvesWithAGrantableRole()
    {
        // Agreed with Rob (task 13, option C): from above only entering, members and grants count
        var org = await SeedOrganizationAsync();
        var workspace = await CreateWorkspaceAsync(org, $"Bulk {org.Suffix}");
        var otherAdmin = await SeedUserAsync($"kc-oadmin-{org.Suffix}", $"oadmin-{org.Suffix}@example.com");
        await SeedMembershipAsync(otherAdmin, org.TenantId);
        await AssignRoleToUserAsync(otherAdmin, org.AdminRoleId, org.TenantId);
        var token = Fixture.GenerateTestToken(otherAdmin, org.TenantId, additionalClaims: [new Claim("scp", $"workspace:{workspace}")]);

        var list = await SendAsync(HttpMethod.Get, "/api/members", token);
        var grantable = await SendAsync(HttpMethod.Get, "/api/members/grantable-roles", token);

        list.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        grantable.StatusCode.Should().Be(HttpStatusCode.OK, await grantable.Content.ReadAsStringAsync());
        var roles = (await DataAsync(grantable)).EnumerateArray().ToList();
        var workspaceAdmin = roles.Single(r => r.GetProperty("name").GetString() == AuthRoleNames.AdminOf("Workspace"));

        var added = await SendAsync(
            HttpMethod.Post, "/api/members/bulk", token,
            new { userIds = new[] { otherAdmin }, roleId = workspaceAdmin.GetProperty("id").GetGuid() });

        var outcome = (await DataAsync(added)).EnumerateArray().Single();
        outcome.GetProperty("roleGiven").GetBoolean().Should().BeTrue(outcome.ToString());
        (await SendAsync(HttpMethod.Get, "/api/members", token)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GrantableRoles_PlainMember_None()
    {
        var org = await SeedOrganizationAsync();

        var roles = await DataAsync(await SendAsync(HttpMethod.Get, "/api/members/grantable-roles", org.MemberToken));

        roles.EnumerateArray().Should().BeEmpty();
    }

    // ── Helpers ───────────────────────────────────────────────────

    private string WorkspaceToken(Organization org, Guid workspaceId)
        => Fixture.GenerateTestToken(org.AdminId, org.TenantId, additionalClaims: [new Claim("scp", $"workspace:{workspaceId}")]);

    private async Task<List<JsonElement>> CandidatesAsync(Organization org, Guid workspaceId)
    {
        var response = await SendAsync(HttpMethod.Get, "/api/members/candidates?pageSize=100", WorkspaceToken(org, workspaceId));
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("items").EnumerateArray().ToList();
    }

    private async Task<Guid> CreateWorkspaceAsync(Organization org, string name)
    {
        var response = await SendAsync(HttpMethod.Post, "/api/workspaces", org.AdminToken, new { name });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("id").GetGuid();
    }
}
