using System.Net;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Entities;
using GroundUp.Core.Abstractions;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-116 task 1: a scope's implicit role through <c>/api/scopes/{levelKey}/{scopeId}/implicit-role</c>,
/// on the host's teams (under a tenant): reading, setting, clearing, the refusals, and what it does to
/// deleting the role or the team.
/// </summary>
[Collection("AuthFlow")]
public sealed class ScopeAccessApiTests : AdminApiTestBase
{
    public ScopeAccessApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    // ── Reading ───────────────────────────────────────────────────

    [Fact]
    public async Task Get_TeamWithoutOne_ReturnsNull()
    {
        var org = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);

        var response = await SendAsync(HttpMethod.Get, ImplicitRoleUrl(teamId), org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await DataAsync(response)).ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Get_ByAMemberOfAnotherOrganization_NotFound()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);

        var response = await SendAsync(HttpMethod.Get, ImplicitRoleUrl(teamId), other.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.ScopeNotFound);
    }

    // ── Setting and clearing ──────────────────────────────────────

    [Fact]
    public async Task Set_AsTenantAdmin_SavedWithTheParentAndReadBack()
    {
        var org = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        var viewerId = await SeedTeamRoleAsync(org, "Viewer", "gu116.items.read");

        var response = await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.AdminToken, new { roleId = viewerId });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var data = await DataAsync(response);
        data.GetProperty("roleId").GetGuid().Should().Be(viewerId);
        data.GetProperty("roleName").GetString().Should().Be("Viewer");
        data.GetProperty("ownerScopeId").GetGuid().Should().Be(org.TenantId);
        data.GetProperty("parentLevelKey").GetString().Should().Be("tenant");
        data.GetProperty("parentScopeId").GetGuid().Should().Be(org.TenantId);

        await using var auth = Fixture.CreateAuthDbContext();
        var row = await auth.ScopeImplicitRoles.SingleAsync(r => r.ScopeId == teamId);
        row.LevelId.Should().Be(await TeamLevelIdAsync());
        row.ParentLevelId.Should().Be(TestLevels.TenantId);
        row.ParentScopeId.Should().Be(org.TenantId);
        row.RoleId.Should().Be(viewerId);

        var read = await SendAsync(HttpMethod.Get, ImplicitRoleUrl(teamId), org.AdminToken);
        (await DataAsync(read)).GetProperty("roleId").GetGuid().Should().Be(viewerId);
    }

    [Fact]
    public async Task Set_AnotherRole_ReplacesTheRow()
    {
        var org = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        var viewerId = await SeedTeamRoleAsync(org, "Viewer", "gu116.items.read");
        var editorId = await SeedTeamRoleAsync(org, "Editor", "gu116.items.read", "gu116.items.write");
        await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.AdminToken, new { roleId = viewerId });

        var response = await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.AdminToken, new { roleId = editorId });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        await using var auth = Fixture.CreateAuthDbContext();
        (await auth.ScopeImplicitRoles.Where(r => r.ScopeId == teamId).Select(r => r.RoleId).ToListAsync())
            .Should().Equal(editorId);
    }

    [Fact]
    public async Task Set_TheSameRoleAgain_ChangesNothing()
    {
        var org = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        var viewerId = await SeedTeamRoleAsync(org, "Viewer", "gu116.items.read");
        await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.AdminToken, new { roleId = viewerId });
        DateTime? updatedBefore;
        await using (var before = Fixture.CreateAuthDbContext())
        {
            updatedBefore = (await before.ScopeImplicitRoles.SingleAsync(r => r.ScopeId == teamId)).UpdatedAt;
        }

        var response = await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.AdminToken, new { roleId = viewerId });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await using var after = Fixture.CreateAuthDbContext();
        (await after.ScopeImplicitRoles.SingleAsync(r => r.ScopeId == teamId)).UpdatedAt.Should().Be(updatedBefore);
    }

    [Fact]
    public async Task Clear_RemovesTheRow_AndClearingAgainIsFine()
    {
        var org = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        var viewerId = await SeedTeamRoleAsync(org, "Viewer", "gu116.items.read");
        await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.AdminToken, new { roleId = viewerId });

        var cleared = await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.AdminToken, new { roleId = (Guid?)null });
        var again = await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.AdminToken, new { roleId = (Guid?)null });

        cleared.StatusCode.Should().Be(HttpStatusCode.OK, await cleared.Content.ReadAsStringAsync());
        (await DataAsync(cleared)).ValueKind.Should().Be(JsonValueKind.Null);
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        await using var auth = Fixture.CreateAuthDbContext();
        (await auth.ScopeImplicitRoles.AnyAsync(r => r.ScopeId == teamId)).Should().BeFalse();
    }

    // ── Refusals ──────────────────────────────────────────────────

    [Fact]
    public async Task Set_AtATopLevelOrganization_ScopeHasNoParent()
    {
        var org = await SeedOrganizationAsync();
        var roleId = await SeedRoleAsync(org.TenantId, $"Tenant Viewer {org.Suffix}");

        var response = await SendAsync(HttpMethod.Put, $"/api/scopes/tenant/{org.TenantId}/implicit-role", org.AdminToken, new { roleId });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.ScopeHasNoParent);
    }

    [Fact]
    public async Task Set_ABuiltInRole_Refused()
    {
        var org = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        Guid teamAdminId;
        await using (var auth = Fixture.CreateAuthDbContext())
        {
            teamAdminId = await auth.Roles.Where(r => r.IsBuiltIn && r.Name == AuthRoleNames.AdminOf("Team")).Select(r => r.Id).SingleAsync();
        }

        var response = await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.AdminToken, new { roleId = teamAdminId });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.RoleIsBuiltIn);
    }

    [Fact]
    public async Task Set_AtAChildOrganization_ATenantRole_Saved()
    {
        var org = await SeedOrganizationAsync();
        var childId = await SeedChildOrganizationAsync(org);
        var roleId = await SeedRoleAsync(org.TenantId, $"Org Viewer {org.Suffix}");

        var response = await SendAsync(HttpMethod.Put, $"/api/scopes/tenant/{childId}/implicit-role", org.AdminToken, new { roleId });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await DataAsync(response)).GetProperty("parentScopeId").GetGuid().Should().Be(org.TenantId);
    }

    [Fact]
    public async Task Set_AtAChildOrganization_ARoleOfALevelBelow_NotAssignableHere()
    {
        var org = await SeedOrganizationAsync();
        var childId = await SeedChildOrganizationAsync(org);
        var teamRoleId = await SeedTeamRoleAsync(org, "Viewer", "gu116.items.read");

        var response = await SendAsync(HttpMethod.Put, $"/api/scopes/tenant/{childId}/implicit-role", org.AdminToken, new { roleId = teamRoleId });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.RoleNotAssignableHere);
    }

    [Fact]
    public async Task Set_AtATeam_ARoleOfALevelAbove_NotFound()
    {
        // Not visible at the team, as for grants
        var org = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        var tenantRoleId = await SeedRoleAsync(org.TenantId, $"Tenant Viewer {org.Suffix}");

        var response = await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.AdminToken, new { roleId = tenantRoleId });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Set_ARoleOfAnotherOrganization_NotFound()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        var foreignRoleId = await SeedTeamRoleAsync(other, "Viewer", "gu116.items.read");

        var response = await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.AdminToken, new { roleId = foreignRoleId });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Set_ByATeamMemberWithoutTheRight_Forbidden()
    {
        var org = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        var viewerId = await SeedTeamRoleAsync(org, "Viewer", "gu116.items.read");
        await SeedTeamMembershipAsync(org.MemberId, org.TenantId, teamId);

        var response = await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.MemberToken, new { roleId = viewerId });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await using var auth = Fixture.CreateAuthDbContext();
        (await auth.ScopeImplicitRoles.AnyAsync(r => r.ScopeId == teamId)).Should().BeFalse();
    }

    [Fact]
    public async Task Set_ByAHolderOfRolesAssignWithoutTheRolesPermissions_PermissionNotHeld()
    {
        var org = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        var editorId = await SeedTeamRoleAsync(org, "Editor", "gu116.items.read", "gu116.items.write");
        var assignerId = await SeedTeamRoleAsync(org, "Assigner", PermissionKeysAuth.RolesAssign);
        await SeedTeamMembershipAsync(org.MemberId, org.TenantId, teamId);
        await SeedTeamAssignmentAsync(org.MemberId, assignerId, teamId);

        var response = await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.MemberToken, new { roleId = editorId });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, await response.Content.ReadAsStringAsync());
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.PermissionNotHeld);
    }

    [Fact]
    public async Task Set_ByAnOutsider_NotFound()
    {
        var org = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        var viewerId = await SeedTeamRoleAsync(org, "Viewer", "gu116.items.read");

        // A member of the organization who is not in the team cannot enter it
        var response = await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.MemberToken, new { roleId = viewerId });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ── Role and team deletion ────────────────────────────────────

    [Fact]
    public async Task DeleteRole_UsedAsAnImplicitRole_InUse()
    {
        var org = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        var viewerId = await SeedTeamRoleAsync(org, "Viewer", "gu116.items.read");
        await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.AdminToken, new { roleId = viewerId });

        var response = await SendAsync(HttpMethod.Delete, $"/api/roles/{viewerId}", org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict, await response.Content.ReadAsStringAsync());
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.RoleInUse);
        (await ErrorsAsync(response)).Should().Contain("It is the members' role of 1 scope.");
    }

    [Fact]
    public async Task DeleteTeam_RemovesItsImplicitRole()
    {
        var org = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        var viewerId = await SeedTeamRoleAsync(org, "Viewer", "gu116.items.read");
        await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.AdminToken, new { roleId = viewerId });

        var deleted = await SendAsync(HttpMethod.Delete, $"/api/teams/{teamId}", org.AdminToken);

        deleted.StatusCode.Should().Be(HttpStatusCode.OK, await deleted.Content.ReadAsStringAsync());
        await using var auth = Fixture.CreateAuthDbContext();
        (await auth.ScopeImplicitRoles.AnyAsync(r => r.ScopeId == teamId)).Should().BeFalse();
        (await auth.Roles.AnyAsync(r => r.Id == viewerId)).Should().BeTrue("the role belongs to the organization");
    }

    // ── Helpers ───────────────────────────────────────────────────

    private static string ImplicitRoleUrl(Guid teamId) => $"/api/scopes/team/{teamId}/implicit-role";

    /// <summary>A team created by the organization's Tenant Admin (who becomes its member and Team Admin).</summary>
    private async Task<Guid> CreateTeamAsync(Organization org)
    {
        var response = await SendAsync(HttpMethod.Post, "/api/teams", org.AdminToken, new { name = $"Team {Guid.NewGuid():N}" });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("id").GetGuid();
    }

    /// <summary>A role owned by the organization, assignable at teams, with a policy holding <paramref name="keys"/>.</summary>
    private async Task<Guid> SeedTeamRoleAsync(Organization org, string name, params string[] keys)
    {
        var teamLevelId = await TeamLevelIdAsync();
        var permissionIds = new List<Guid>();
        foreach (var key in keys)
        {
            permissionIds.Add(await EnsurePermissionAsync(key));
        }

        await using var context = Fixture.CreateAuthDbContext();
        var role = new Role
        {
            Name = name,
            RoleType = GroundUp.Auth.Core.Enums.RoleType.Custom,
            OwnerLevelId = TestLevels.TenantId,
            OwnerScopeId = org.TenantId,
            AssignableLevelId = teamLevelId
        };
        var policy = new Policy { Name = $"{name} {Guid.NewGuid():N}", OwnerLevelId = TestLevels.TenantId, OwnerScopeId = org.TenantId };
        context.Roles.Add(role);
        context.Policies.Add(policy);
        foreach (var permissionId in permissionIds)
        {
            context.PolicyPermissions.Add(new PolicyPermission { Policy = policy, PermissionId = permissionId });
        }

        context.RolePolicies.Add(new RolePolicy { Role = role, Policy = policy });
        await context.SaveChangesAsync();
        return role.Id;
    }

    /// <summary>An Active membership at the team, under the user's membership at the tenant.</summary>
    private async Task SeedTeamMembershipAsync(Guid userId, Guid tenantId, Guid teamId)
    {
        var teamLevelId = await TeamLevelIdAsync();
        await using var context = Fixture.CreateAuthDbContext();
        var parent = await context.Memberships.SingleAsync(m => m.UserId == userId && m.ScopeId == tenantId);
        context.Memberships.Add(new Membership { UserId = userId, LevelId = teamLevelId, ScopeId = teamId, ParentMembershipId = parent.Id });
        await context.SaveChangesAsync();
    }

    private async Task SeedTeamAssignmentAsync(Guid userId, Guid roleId, Guid teamId)
    {
        var teamLevelId = await TeamLevelIdAsync();
        await using var context = Fixture.CreateAuthDbContext();
        context.UserRoles.Add(new UserRole { UserId = userId, RoleId = roleId, LevelId = teamLevelId, ScopeId = teamId });
        await context.SaveChangesAsync();
    }

    /// <summary>An organization under <paramref name="org"/>; its Tenant Admin counts there (Tenant inherits roles).</summary>
    private async Task<Guid> SeedChildOrganizationAsync(Organization org)
    {
        await using var context = Fixture.CreateAuthDbContext();
        var child = new Tenant
        {
            Name = $"Child {Guid.NewGuid():N}",
            Slug = $"child-{Guid.NewGuid():N}",
            ParentTenantId = org.TenantId,
            OnboardingMode = GroundUp.Auth.Core.Enums.OnboardingMode.InviteOnly,
            IsActive = true
        };
        context.Tenants.Add(child);
        await context.SaveChangesAsync();
        return child.Id;
    }

    private async Task<Guid> TeamLevelIdAsync()
    {
        using var scope = Fixture.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<IScopeLevelRegistry>().GetAsync("team"))!.Id;
    }
}
