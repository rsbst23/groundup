using System.Net;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-116 task 1: a scope's implicit role through <c>/api/scopes/{levelKey}/{scopeId}/implicit-role</c>,
/// on the host's teams (under a tenant): reading, setting, clearing, the refusals, and what it does to
/// deleting the role or the team.
/// </summary>
[Collection("AuthFlow")]
public sealed class ScopeAccessApiTests : TeamAccessTestBase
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
}
