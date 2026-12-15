using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using GroundUp.Auth.Api.Middleware;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// Shared setup for the implicit access tests (GU-116) on the host's teams: teams created through the
/// API, roles owned by the organization and assignable at teams, memberships and assignments seeded
/// directly, the implicit role set through the API, and permission checks through the real service.
/// </summary>
public abstract class TeamAccessTestBase : AdminApiTestBase
{
    protected TeamAccessTestBase(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    protected static string ImplicitRoleUrl(Guid teamId) => $"/api/scopes/team/{teamId}/implicit-role";

    /// <summary>A team created by the organization's Tenant Admin (who becomes its member and Team Admin).</summary>
    protected async Task<Guid> CreateTeamAsync(Organization org, string? name = null, string? key = null)
    {
        var response = await SendAsync(HttpMethod.Post, "/api/teams", org.AdminToken, new { name = name ?? $"Team {Guid.NewGuid():N}", key });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("id").GetGuid();
    }

    /// <summary>Sets the team's implicit role through the API as the Tenant Admin (null clears it).</summary>
    protected async Task SetImplicitRoleAsync(Organization org, Guid teamId, Guid? roleId)
    {
        var response = await SendAsync(HttpMethod.Put, ImplicitRoleUrl(teamId), org.AdminToken, new { roleId });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    /// <summary>A role owned by the organization, assignable at teams, whose policy allows <paramref name="keys"/>.</summary>
    protected Task<Guid> SeedTeamRoleAsync(Organization org, string name, params string[] keys)
        => SeedTeamRoleAsync(org, name, keys, []);

    /// <summary>A role owned by the organization, assignable at teams, whose policy allows and denies keys.</summary>
    protected async Task<Guid> SeedTeamRoleAsync(Organization org, string name, string[] allow, string[] deny)
    {
        var teamLevelId = await TeamLevelIdAsync();
        var links = new List<(Guid PermissionId, PermissionEffect Effect)>();
        foreach (var key in allow)
        {
            links.Add((await EnsurePermissionAsync(key), PermissionEffect.Allow));
        }

        foreach (var key in deny)
        {
            links.Add((await EnsurePermissionAsync(key), PermissionEffect.Deny));
        }

        await using var context = Fixture.CreateAuthDbContext();
        var role = new Role
        {
            Name = name,
            RoleType = RoleType.Custom,
            OwnerLevelId = TestLevels.TenantId,
            OwnerScopeId = org.TenantId,
            AssignableLevelId = teamLevelId
        };
        context.Roles.Add(role);
        if (links.Count > 0)
        {
            var policy = new Policy { Name = $"{name} {Guid.NewGuid():N}", OwnerLevelId = TestLevels.TenantId, OwnerScopeId = org.TenantId };
            context.Policies.Add(policy);
            foreach (var (permissionId, effect) in links)
            {
                context.PolicyPermissions.Add(new PolicyPermission { Policy = policy, PermissionId = permissionId, Effect = effect });
            }

            context.RolePolicies.Add(new RolePolicy { Role = role, Policy = policy });
        }

        await context.SaveChangesAsync();
        return role.Id;
    }

    /// <summary>A user with an Active membership at the organization, and their token there.</summary>
    protected async Task<(Guid UserId, string Token)> SeedOrganizationMemberAsync(Organization org, string name)
    {
        var userId = await SeedUserAsync($"kc-{name}-{Guid.NewGuid():N}", $"{name}-{Guid.NewGuid():N}@example.com", name);
        await SeedMembershipAsync(userId, org.TenantId);
        return (userId, Fixture.GenerateTestToken(userId, org.TenantId));
    }

    /// <summary>An Active membership at the team, under the user's membership at the tenant.</summary>
    protected async Task<Guid> SeedTeamMembershipAsync(Guid userId, Guid tenantId, Guid teamId)
    {
        var teamLevelId = await TeamLevelIdAsync();
        await using var context = Fixture.CreateAuthDbContext();
        var parent = await context.Memberships.SingleAsync(m => m.UserId == userId && m.ScopeId == tenantId);
        var membership = new Membership { UserId = userId, LevelId = teamLevelId, ScopeId = teamId, ParentMembershipId = parent.Id };
        context.Memberships.Add(membership);
        await context.SaveChangesAsync();
        return membership.Id;
    }

    protected async Task SeedTeamAssignmentAsync(Guid userId, Guid roleId, Guid teamId)
    {
        var teamLevelId = await TeamLevelIdAsync();
        await using var context = Fixture.CreateAuthDbContext();
        context.UserRoles.Add(new UserRole { UserId = userId, RoleId = roleId, LevelId = teamLevelId, ScopeId = teamId });
        await context.SaveChangesAsync();
    }

    /// <summary>An organization under <paramref name="org"/>; its Tenant Admin counts there (Tenant inherits roles).</summary>
    protected async Task<Guid> SeedChildOrganizationAsync(Organization org)
    {
        await using var context = Fixture.CreateAuthDbContext();
        var child = new Tenant
        {
            Name = $"Child {Guid.NewGuid():N}",
            Slug = $"child-{Guid.NewGuid():N}",
            ParentTenantId = org.TenantId,
            OnboardingMode = OnboardingMode.InviteOnly,
            IsActive = true
        };
        context.Tenants.Add(child);
        await context.SaveChangesAsync();
        return child.Id;
    }

    /// <summary>The permission check at a team, through the host's permission service.</summary>
    protected async Task<bool> CanAsync(Guid userId, string key, Guid teamId)
    {
        using var scope = Fixture.Services.CreateScope();
        var permissions = scope.ServiceProvider.GetRequiredService<IPermissionService>();
        return await permissions.HasPermissionAtScopeAsync(userId, key, new ScopeRef(await TeamLevelIdAsync(), teamId));
    }

    /// <summary>Whether the token's user may enter the team: its implicit role reads with 200, else 404.</summary>
    protected async Task<bool> CanEnterAsync(string token, Guid teamId)
    {
        var response = await SendAsync(HttpMethod.Get, ImplicitRoleUrl(teamId), token);
        response.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NotFound);
        return response.StatusCode == HttpStatusCode.OK;
    }

    /// <summary>A request in the team's scope (<c>X-GroundUp-Scope: team:{id}</c>).</summary>
    protected Task<HttpResponseMessage> SendInTeamAsync(HttpMethod method, string url, string token, Guid teamId, object? body = null)
    {
        var request = CreateBearerRequest(method, url, token);
        request.Headers.Add(RequestScopeResolutionMiddleware.HeaderName, $"team:{teamId}");
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return Client.SendAsync(request);
    }

    protected async Task<Guid> TeamLevelIdAsync()
    {
        using var scope = Fixture.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<IScopeLevelRegistry>().GetAsync("team"))!.Id;
    }
}
