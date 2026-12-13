using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Host.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-105 task 9b through the sample app: creating a team makes its creator a member (under their
/// tenant membership) and its Team Admin; only a member of the tenant or a System Admin may create
/// one; deleting it removes its memberships and assignments first.
/// </summary>
[Collection("AuthFlow")]
public sealed class TeamLifecycleTests : AdminApiTestBase
{
    public TeamLifecycleTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task Create_ByATenantMember_CreatorIsMemberAndTeamAdmin()
    {
        var org = await SeedOrganizationAsync();

        var response = await SendAsync(HttpMethod.Post, "/api/teams", org.MemberToken, new { name = $"Case {org.Suffix}" });

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var teamId = (await DataAsync(response)).GetProperty("id").GetGuid();

        await using var auth = Fixture.CreateAuthDbContext();
        var tenantMembership = await auth.Memberships.SingleAsync(m => m.UserId == org.MemberId && m.ScopeId == org.TenantId);
        var membership = await auth.Memberships.SingleAsync(m => m.UserId == org.MemberId && m.ScopeId == teamId);
        membership.Status.Should().Be(MembershipStatus.Active);
        membership.ParentMembershipId.Should().Be(tenantMembership.Id);
        membership.LevelId.Should().Be(await TeamLevelIdAsync());

        var assignment = await auth.UserRoles.Include(ur => ur.Role).SingleAsync(ur => ur.UserId == org.MemberId && ur.ScopeId == teamId);
        assignment.Role.IsBuiltIn.Should().BeTrue();
        assignment.Role.Name.Should().Be(AuthRoleNames.AdminOf("Team"));
        assignment.Source.Should().Be(RoleAssignmentSource.Provisioning);
    }

    [Fact]
    public async Task Create_NotAMemberOfTheTenant_ForbiddenAndNothingSaved()
    {
        var org = await SeedOrganizationAsync();
        var outsider = await SeedUserAsync($"kc-out-{org.Suffix}", $"out-{org.Suffix}@example.com");
        var name = $"Not Mine {org.Suffix}";

        var response = await SendAsync(HttpMethod.Post, "/api/teams", Fixture.GenerateTestToken(outsider, org.TenantId), new { name });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await using var sample = SampleContext();
        (await sample.Teams.AnyAsync(w => w.Name == name)).Should().BeFalse();
    }

    [Fact]
    public async Task Create_BySystemAdminOutsideTheTenant_NoMembershipThere()
    {
        // Agreed with Rob: a System Admin can already enter and manage it
        var org = await SeedOrganizationAsync();
        var admin = await SeedUserAsync($"kc-sa-{org.Suffix}", $"sa-{org.Suffix}@example.com");
        await SeedSystemAdminAsync(admin);

        var response = await SendAsync(HttpMethod.Post, "/api/teams", Fixture.GenerateTestToken(admin, org.TenantId), new { name = $"Ops {org.Suffix}" });

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var teamId = (await DataAsync(response)).GetProperty("id").GetGuid();
        await using var auth = Fixture.CreateAuthDbContext();
        (await auth.Memberships.AnyAsync(m => m.ScopeId == teamId)).Should().BeFalse();
    }

    [Fact]
    public async Task Delete_RemovesTheTeamsMembershipsAndAssignments()
    {
        var org = await SeedOrganizationAsync();
        var created = await SendAsync(HttpMethod.Post, "/api/teams", org.MemberToken, new { name = $"Short Lived {org.Suffix}" });
        var teamId = (await DataAsync(created)).GetProperty("id").GetGuid();

        var deleted = await SendAsync(HttpMethod.Delete, $"/api/teams/{teamId}", org.MemberToken);

        deleted.StatusCode.Should().Be(HttpStatusCode.OK, await deleted.Content.ReadAsStringAsync());
        await using var auth = Fixture.CreateAuthDbContext();
        (await auth.Memberships.AnyAsync(m => m.ScopeId == teamId)).Should().BeFalse();
        (await auth.UserRoles.AnyAsync(ur => ur.ScopeId == teamId)).Should().BeFalse();
        (await auth.Memberships.AnyAsync(m => m.UserId == org.MemberId && m.ScopeId == org.TenantId)).Should().BeTrue("the tenant membership stays");
        await using var sample = SampleContext();
        (await sample.Teams.AnyAsync(w => w.Id == teamId)).Should().BeFalse();
    }

    // ── Helpers ───────────────────────────────────────────────────

    private HostDbContext SampleContext()
        => new(new DbContextOptionsBuilder<HostDbContext>().UseNpgsql(Fixture.ConnectionString).Options);

    private async Task<Guid> TeamLevelIdAsync()
    {
        using var scope = Fixture.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<IScopeLevelRegistry>().GetAsync("team"))!.Id;
    }

    /// <summary>The built-in System Admin role at System, through a System membership.</summary>
    private async Task SeedSystemAdminAsync(Guid userId)
    {
        await using var context = Fixture.CreateAuthDbContext();
        var systemAdminId = await context.Roles
            .Where(r => r.IsBuiltIn && r.Name == AuthRoleNames.SystemAdmin)
            .Select(r => r.Id)
            .SingleAsync();
        context.Memberships.Add(GroundUp.Tests.Integration.Scopes.TestLevels.Membership(userId, ScopeIds.System));
        context.UserRoles.Add(GroundUp.Tests.Integration.Scopes.TestLevels.Assignment(userId, systemAdminId, ScopeIds.System));
        await context.SaveChangesAsync();
    }
}
