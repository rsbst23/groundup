using System.Net;
using FluentAssertions;
using GroundUp.Auth.Core.Permissions;
using GroundUp.Auth.Core.Roles;
using GroundUp.Auth.Data.Postgres.Seeders;
using GroundUp.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using GroundUp.Core.Constants;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Host.Roles;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-113: a role an application defines in code (<see cref="TestHostBuiltInRoles"/>), seeded at startup,
/// owned at System, visible read-only below, and usable as an implicit role.
/// <para>
/// The host does not register the provider: a role owned at System shows in every organization's lists, and
/// the other tests assert exact lists. Each test here seeds the role through the real seeder and removes
/// it afterwards (the collection runs one test at a time).
/// </para>
/// </summary>
[Collection("AuthFlow")]
public sealed class BuiltInRoleTests : TeamAccessTestBase, IAsyncLifetime
{
    public BuiltInRoleTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    public async Task InitializeAsync()
    {
        await EnsurePermissionAsync(SettingsPermissionKeys.Read);
        using var scope = Fixture.Services.CreateScope();
        var seeder = new BuiltInRoleSeeder(
            scope.ServiceProvider.GetRequiredService<GroundUp.Auth.Data.Postgres.AuthDbContext>(),
            new BuiltInRoleCatalog([new TestHostBuiltInRoles()]),
            scope.ServiceProvider.GetRequiredService<PermissionCatalog>(),
            scope.ServiceProvider.GetRequiredService<IScopeLevelRegistry>(),
            NullLogger<BuiltInRoleSeeder>.Instance);
        await seeder.SeedAsync();
        // A second run changes nothing
        await seeder.SeedAsync();
    }

    public async Task DisposeAsync()
    {
        await using var context = Fixture.CreateAuthDbContext();
        var role = await context.Roles.Include(r => r.RolePolicies).SingleAsync(r => r.Name == TestHostBuiltInRoles.TeamReaderName);
        var policyIds = role.RolePolicies.Select(rp => rp.PolicyId).ToList();
        context.ScopeImplicitRoles.RemoveRange(context.ScopeImplicitRoles.Where(s => s.RoleId == role.Id));
        context.RolePolicies.RemoveRange(role.RolePolicies);
        context.Roles.Remove(role);
        context.PolicyPermissions.RemoveRange(context.PolicyPermissions.Where(pp => policyIds.Contains(pp.PolicyId)));
        context.Policies.RemoveRange(context.Policies.Where(p => policyIds.Contains(p.Id)));
        await context.SaveChangesAsync();
    }

    private async Task<(Guid RoleId, Guid PolicyId)> SeededAsync()
    {
        await using var context = Fixture.CreateAuthDbContext();
        var role = await context.Roles.Include(r => r.RolePolicies).SingleAsync(r => r.Name == TestHostBuiltInRoles.TeamReaderName);
        role.OwnerScopeId.Should().Be(ScopeIds.System);
        role.IsBuiltIn.Should().BeFalse();
        return (role.Id, role.RolePolicies.Single().PolicyId);
    }

    [Fact]
    public async Task Seeder_CreatesTheRoleAndItsPolicy_WithTheDefinedPermission()
    {
        var (_, policyId) = await SeededAsync();

        await using var context = Fixture.CreateAuthDbContext();
        var keys = await context.PolicyPermissions.Where(pp => pp.PolicyId == policyId).Select(pp => pp.Permission.Key).ToListAsync();
        keys.Should().Equal(SettingsPermissionKeys.Read);
        (await context.Roles.CountAsync(r => r.Name == TestHostBuiltInRoles.TeamReaderName)).Should().Be(1);
    }

    [Fact]
    public async Task Roles_InAnOrganization_ListsItAsDefinedAbove()
    {
        var org = await SeedOrganizationAsync();

        var response = await SendAsync(HttpMethod.Get, "/api/roles?pageSize=100", org.AdminToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var item = (await DataAsync(response)).GetProperty("items").EnumerateArray()
            .Single(r => r.GetProperty("name").GetString() == TestHostBuiltInRoles.TeamReaderName);
        item.GetProperty("isInherited").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Update_ByAnOrganizationAdmin_IsRefused()
    {
        var org = await SeedOrganizationAsync();
        var (roleId, _) = await SeededAsync();

        var response = await SendAsync(HttpMethod.Put, $"/api/roles/{roleId}", org.AdminToken, new { name = "Renamed", description = "x" });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Resolver_FindsTheSeededRoleByName_AnyCase_AndNotAnUnknownOne()
    {
        using var scope = Fixture.Services.CreateScope();
        var resolver = scope.ServiceProvider.GetRequiredService<GroundUp.Auth.Services.Roles.IBuiltInRoleResolver>();
        var (roleId, _) = await SeededAsync();

        (await resolver.FindRoleIdAsync(TestHostBuiltInRoles.TeamReaderName.ToUpperInvariant())).Data.Should().Be(roleId);
        (await resolver.FindRoleIdAsync("No such role")).StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task SetImplicitRole_OfTheSeededRoleOnATeam_Succeeds()
    {
        var org = await SeedOrganizationAsync();
        var teamId = await CreateTeamAsync(org);
        var (roleId, _) = await SeededAsync();

        await SetImplicitRoleAsync(org, teamId, roleId);

        var response = await SendAsync(HttpMethod.Get, ImplicitRoleUrl(teamId), org.AdminToken);
        (await DataAsync(response)).GetProperty("roleId").GetGuid().Should().Be(roleId);
    }
}
