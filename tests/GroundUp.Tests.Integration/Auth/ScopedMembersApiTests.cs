using System.Net;
using System.Security.Claims;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Entities;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-105 task 10a through the sample app: members added at a scope below the top level, roles created
/// for the level below and granted there with <c>?level=&amp;scope=</c>, permissions explained at a
/// workspace, and the System members API.
/// </summary>
[Collection("AuthFlow")]
public sealed class ScopedMembersApiTests : AdminApiTestBase
{
    public ScopedMembersApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    // ── POST /api/members ─────────────────────────────────────────

    [Fact]
    public async Task AddMember_ChildOrganization_MemberOfTheParentAdded_OthersNotAMember()
    {
        var parent = await SeedOrganizationAsync();
        var child = await SeedChildOrganizationAsync(parent.TenantId);

        // parent.MemberId is an Active member of the parent; child.MemberId is not
        var added = await SendAsync(HttpMethod.Post, "/api/members", child.AdminToken, new { userId = parent.MemberId });
        var refused = await SendAsync(HttpMethod.Post, "/api/members", parent.AdminToken, new { userId = child.MemberId });

        added.StatusCode.Should().Be(HttpStatusCode.Created, await added.Content.ReadAsStringAsync());
        await using var context = Fixture.CreateAuthDbContext();
        var parentMembership = await context.Memberships.SingleAsync(m => m.UserId == parent.MemberId && m.ScopeId == parent.TenantId);
        (await context.Memberships.SingleAsync(m => m.UserId == parent.MemberId && m.ScopeId == child.TenantId))
            .ParentMembershipId.Should().Be(parentMembership.Id);
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest, "the parent is a top-level organization: people join it by invitation");
    }

    [Fact]
    public async Task AddMember_NotAMemberOfTheScopeAbove_Conflict()
    {
        var parent = await SeedOrganizationAsync();
        var child = await SeedChildOrganizationAsync(parent.TenantId);
        var stranger = await SeedUserAsync($"kc-str-{child.Suffix}", $"str-{child.Suffix}@example.com");

        var response = await SendAsync(HttpMethod.Post, "/api/members", child.AdminToken, new { userId = stranger });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.NotAMember);
    }

    // ── Roles for the level below, granted there ─────────────────

    [Fact]
    public async Task WorkspaceRole_CreatedAtTheTenant_GrantedInAWorkspaceFromTheTenant()
    {
        var org = await SeedOrganizationAsync();
        var created = await SendAsync(HttpMethod.Post, "/api/roles", org.AdminToken,
            new { name = $"Case Reviewer {org.Suffix}", assignableLevelKey = "workspace" });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var role = await DataAsync(created);
        role.GetProperty("assignableLevelKey").GetString().Should().Be("workspace");
        var roleId = role.GetProperty("id").GetGuid();

        // The admin creates a workspace (and becomes its Admin), then adds the member there
        var workspace = await SendAsync(HttpMethod.Post, "/api/workspaces", org.AdminToken, new { name = $"Case {org.Suffix}" });
        var workspaceId = (await DataAsync(workspace)).GetProperty("id").GetGuid();
        var inWorkspace = TokenAt(org.AdminId, org.TenantId, workspaceId);
        (await SendAsync(HttpMethod.Post, "/api/members", inWorkspace, new { userId = org.MemberId }))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        // Granted from the tenant session, at the workspace
        var at = $"?level=workspace&scope={workspaceId}";
        var granted = await SendAsync(HttpMethod.Post, $"/api/members/{org.MemberId}/roles/{roleId}{at}", org.AdminToken);
        var atTenant = await SendAsync(HttpMethod.Post, $"/api/members/{org.MemberId}/roles/{roleId}", org.AdminToken);
        var explained = await SendAsync(HttpMethod.Get, $"/api/members/{org.MemberId}/permissions{at}", org.AdminToken);

        granted.StatusCode.Should().Be(HttpStatusCode.Created, await granted.Content.ReadAsStringAsync());
        atTenant.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorCodeAsync(atTenant)).Should().Be(AuthErrorCodes.RoleNotAssignableHere);
        explained.StatusCode.Should().Be(HttpStatusCode.OK, await explained.Content.ReadAsStringAsync());
        await using var context = Fixture.CreateAuthDbContext();
        (await context.UserRoles.AnyAsync(ur => ur.UserId == org.MemberId && ur.RoleId == roleId && ur.ScopeId == workspaceId))
            .Should().BeTrue();

        (await SendAsync(HttpMethod.Delete, $"/api/members/{org.MemberId}/roles/{roleId}{at}", org.AdminToken))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RoleAt_AnotherOrganizationsWorkspace_NotFound()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        var workspace = await SendAsync(HttpMethod.Post, "/api/workspaces", other.AdminToken, new { name = $"Theirs {other.Suffix}" });
        var workspaceId = (await DataAsync(workspace)).GetProperty("id").GetGuid();
        var roleId = await SeedRoleAsync(org.TenantId, "Anything");

        var response = await SendAsync(
            HttpMethod.Post, $"/api/members/{org.MemberId}/roles/{roleId}?level=workspace&scope={workspaceId}", org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CreateRole_AssignableAboveTheScope_BadRequest()
    {
        var org = await SeedOrganizationAsync();

        (await SendAsync(HttpMethod.Post, "/api/roles", org.AdminToken, new { name = "Too High", assignableLevelKey = "system" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ── /api/system/members ───────────────────────────────────────

    [Fact]
    public async Task SystemMembers_SystemAdmin_ListsAddsAndRemoves_OthersForbidden()
    {
        var org = await SeedOrganizationAsync();
        var (adminId, systemToken) = await SeedSystemAdminAsync();

        var list = await DataAsync(await SendAsync(HttpMethod.Get, "/api/system/members?pageSize=100", systemToken));
        list.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("userId").GetGuid()).Should().Contain(adminId);

        var added = await SendAsync(HttpMethod.Post, "/api/system/members", systemToken, new { email = $"amember-{org.Suffix}@example.com" });
        added.StatusCode.Should().Be(HttpStatusCode.Created, await added.Content.ReadAsStringAsync());
        (await SendAsync(HttpMethod.Delete, $"/api/system/members/{org.MemberId}", systemToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(HttpMethod.Post, "/api/system/members", systemToken, new { email = "nobody-at-all@example.com" }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await SendAsync(HttpMethod.Get, "/api/system/members", org.AdminToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // ── Helpers ───────────────────────────────────────────────────

    private async Task<Organization> SeedChildOrganizationAsync(Guid parentTenantId)
    {
        var org = await SeedOrganizationAsync();
        await using var context = Fixture.CreateAuthDbContext();
        var tenant = await context.Tenants.SingleAsync(t => t.Id == org.TenantId);
        tenant.ParentTenantId = parentTenantId;
        await context.SaveChangesAsync();
        return org;
    }

    private string TokenAt(Guid userId, Guid tenantId, Guid workspaceId)
        => Fixture.GenerateTestToken(userId, tenantId, additionalClaims: [new Claim("scp", $"workspace:{workspaceId}")]);

    /// <summary>A System Admin (System membership and the built-in role at System) with a tenantless token.</summary>
    private async Task<(Guid UserId, string Token)> SeedSystemAdminAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var userId = await SeedUserAsync($"kc-sysm-{suffix}", $"sysm-{suffix}@example.com");
        await using (var context = Fixture.CreateAuthDbContext())
        {
            var systemAdminId = await context.Set<Role>()
                .Where(r => r.IsBuiltIn && r.Name == AuthRoleNames.SystemAdmin)
                .Select(r => r.Id)
                .SingleAsync();
            context.Memberships.Add(TestLevels.Membership(userId, ScopeIds.System));
            context.Set<UserRole>().Add(TestLevels.Assignment(userId, systemAdminId, ScopeIds.System));
            await context.SaveChangesAsync();
        }

        return (userId, Fixture.GenerateTestToken(userId));
    }
}
