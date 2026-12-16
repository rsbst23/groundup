using System.Net;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Tests.Host.Permissions;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-105 task 8b through the sample app: roles and policies are managed at the current scope. A
/// child organization sees and uses its parent's (read-only there); System-only permissions stay in
/// System policies on System roles; a System Admin manages roles and policies at System.
/// </summary>
[Collection("AuthFlow")]
public sealed class ScopedRolesAndPoliciesApiTests : AdminApiTestBase
{
    public ScopedRolesAndPoliciesApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task ChildOrganization_ListsAndAttachesTheParentsPolicy_ButCannotChangeIt()
    {
        var parent = await SeedOrganizationAsync();
        var child = await SeedChildOrganizationAsync(parent.TenantId);
        await EnsurePermissionAsync(PermissionKeysAuth.MembersRead);
        var shared = await CreatePolicyAsync(parent.AdminToken, $"Shared {parent.Suffix}", PermissionKeysAuth.MembersRead);
        var roleId = await SeedRoleAsync(child.TenantId, "Reviewer");

        var list = await DataAsync(await SendAsync(HttpMethod.Get, "/api/policies?pageSize=100", child.AdminToken));
        var listed = list.GetProperty("items").EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == shared);
        listed.GetProperty("isInherited").GetBoolean().Should().BeTrue();
        listed.GetProperty("ownerScopeId").GetGuid().Should().Be(parent.TenantId);
        // The detail names its owner too, so the policy editor can show it read-only (GU-105 task 13)
        var detail = await DataAsync(await SendAsync(HttpMethod.Get, $"/api/policies/{shared}", child.AdminToken));
        detail.GetProperty("ownerScopeId").GetGuid().Should().Be(parent.TenantId);

        (await SendAsync(HttpMethod.Post, $"/api/roles/{roleId}/policies/{shared}", child.AdminToken))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        (await SendAsync(HttpMethod.Put, $"/api/policies/{shared}", child.AdminToken, new { name = "Mine now" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Put, $"/api/policies/{shared}/permissions", child.AdminToken, new { permissionKeys = Array.Empty<string>() }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Delete, $"/api/policies/{shared}", child.AdminToken))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ChildOrganization_SeesTheParentsRole_ReadOnly()
    {
        var parent = await SeedOrganizationAsync();
        var child = await SeedChildOrganizationAsync(parent.TenantId);
        var created = await SendAsync(HttpMethod.Post, "/api/roles", parent.AdminToken, new { name = "Auditor", roleType = (int)RoleType.Application });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var roleId = (await DataAsync(created)).GetProperty("id").GetGuid();

        var read = await DataAsync(await SendAsync(HttpMethod.Get, $"/api/roles/{roleId}", child.AdminToken));
        read.GetProperty("isInherited").GetBoolean().Should().BeTrue();
        read.GetProperty("ownerScopeId").GetGuid().Should().Be(parent.TenantId);

        var rename = await SendAsync(HttpMethod.Put, $"/api/roles/{roleId}", child.AdminToken, new { name = "Renamed", description = (string?)null });
        rename.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Delete, $"/api/roles/{roleId}", child.AdminToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // A sibling of the child does not see it at all
        var other = await SeedOrganizationAsync();
        (await SendAsync(HttpMethod.Get, $"/api/roles/{roleId}", other.AdminToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SystemAdmin_ManagesRolesAndPoliciesAtSystem_AndSystemOnlyPolicyStaysOffTenantRoles()
    {
        var systemToken = await SeedSystemAdminTokenAsync();
        var org = await SeedOrganizationAsync();
        await EnsurePermissionAsync(TestHostPermissions.SystemOnlyKey);

        // System-only permissions are allowed in a policy owned at System
        var platform = await CreatePolicyAsync(systemToken, $"Platform {org.Suffix}", TestHostPermissions.SystemOnlyKey);

        var created = await SendAsync(HttpMethod.Post, "/api/roles", systemToken, new { name = $"Operator {org.Suffix}", roleType = (int)RoleType.Application });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var systemRole = await DataAsync(created);
        systemRole.GetProperty("ownerLevelKey").GetString().Should().Be(ScopeLevelKeys.System);
        systemRole.GetProperty("assignableLevelKey").GetString().Should().Be(ScopeLevelKeys.System);
        var systemRoleId = systemRole.GetProperty("id").GetGuid();

        (await SendAsync(HttpMethod.Post, $"/api/roles/{systemRoleId}/policies/{platform}", systemToken))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        var roles = await DataAsync(await SendAsync(HttpMethod.Get, "/api/roles?pageSize=100", systemToken));
        roles.GetProperty("items").EnumerateArray().Select(r => r.GetProperty("id").GetGuid()).Should().Contain(systemRoleId);

        // The organization sees the System policy but cannot put it on its own role
        var tenantRoleId = await SeedRoleAsync(org.TenantId, "Helper");
        var refused = await SendAsync(HttpMethod.Post, $"/api/roles/{tenantRoleId}/policies/{platform}", org.AdminToken);
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorsAsync(refused)).Should().Equal(TestHostPermissions.SystemOnlyKey);

        // The System role is not visible to the organization
        (await SendAsync(HttpMethod.Get, $"/api/roles/{systemRoleId}", org.AdminToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task TenantPolicy_SystemOnlyKey_Refused()
    {
        var org = await SeedOrganizationAsync();
        await EnsurePermissionAsync(TestHostPermissions.SystemOnlyKey);

        var response = await SendAsync(HttpMethod.Post, "/api/policies", org.AdminToken,
            new { name = "Sneaky", permissionKeys = new[] { TestHostPermissions.SystemOnlyKey } });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ── Invitations and join links offer roles owned above (GU-105 G1, task 9c) ──

    [Fact]
    public async Task ChildOrganization_InvitesWithTheParentsRole_PendingMemberHoldsItInTheChild()
    {
        var parent = await SeedOrganizationAsync();
        var child = await SeedChildOrganizationAsync(parent.TenantId);
        var parentRoleId = await SeedRoleAsync(parent.TenantId, "Auditor");
        var email = $"invitee-{child.Suffix}@example.com";

        var response = await SendAsync(HttpMethod.Post, "/api/invitations", child.AdminToken, new { email, roleId = parentRoleId });

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        await using var context = Fixture.CreateAuthDbContext();
        var invitee = await context.Users.SingleAsync(u => u.Email == email);
        (await context.Memberships.SingleAsync(m => m.UserId == invitee.Id && m.ScopeId == child.TenantId))
            .Status.Should().Be(MembershipStatus.Pending);
        (await context.UserRoles.AnyAsync(ur => ur.UserId == invitee.Id && ur.RoleId == parentRoleId && ur.ScopeId == child.TenantId))
            .Should().BeTrue();
    }

    [Fact]
    public async Task ChildOrganization_JoinLinkWithTheParentsRole_Created_SiblingsRoleNotFound()
    {
        var parent = await SeedOrganizationAsync();
        var child = await SeedChildOrganizationAsync(parent.TenantId);
        var sibling = await SeedOrganizationAsync();
        var parentRoleId = await SeedRoleAsync(parent.TenantId, "Visitor");
        var siblingRoleId = await SeedRoleAsync(sibling.TenantId, "Visitor");

        (await SendAsync(HttpMethod.Post, "/api/join-links", child.AdminToken, new { roleId = parentRoleId }))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await SendAsync(HttpMethod.Post, "/api/join-links", child.AdminToken, new { roleId = siblingRoleId }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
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

    /// <summary>A System Admin (System membership and the built-in role at System) with a tenantless token: the current scope is System.</summary>
    private async Task<string> SeedSystemAdminTokenAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var userId = await SeedUserAsync($"kc-sysadmin-{suffix}", $"sysadmin-{suffix}@example.com");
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

        return Fixture.GenerateTestToken(userId);
    }

    private async Task<Guid> CreatePolicyAsync(string token, string name, params string[] keys)
    {
        var response = await SendAsync(HttpMethod.Post, "/api/policies", token, new { name, permissionKeys = keys });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("id").GetGuid();
    }
}
