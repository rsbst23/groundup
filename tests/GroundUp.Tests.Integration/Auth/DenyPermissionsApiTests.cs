using System.Net;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-103 task 2: explicit Deny through the sample app (the real permission service, the
/// authorization proxy, <c>/auth/me</c>) and the hierarchy check on real tenants.
/// Policies with effects are seeded directly; writing effects through the API comes in task 3.
/// </summary>
[Collection("AuthFlow")]
public sealed class DenyPermissionsApiTests : AdminApiTestBase
{
    public DenyPermissionsApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    // ── Current tenant ────────────────────────────────────────────

    [Fact]
    public async Task Endpoint_MemberAllowedAndDenied_Returns403PermissionRequired()
    {
        var org = await SeedOrganizationAsync();
        await GrantPermissionsAsync(org, org.MemberId, PermissionKeysAuth.MembersRead);
        await SeedRoleWithEffectAsync(org.TenantId, org.MemberId, PermissionEffect.Deny, PermissionKeysAuth.MembersRead);

        var response = await SendAsync(HttpMethod.Get, "/api/members", org.MemberToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorCodeAsync(response)).Should().Be("PERMISSION_REQUIRED");
    }

    [Fact]
    public async Task Endpoint_MemberAllowedWithoutDeny_Returns200()
    {
        var org = await SeedOrganizationAsync();
        await GrantPermissionsAsync(org, org.MemberId, PermissionKeysAuth.MembersRead);
        await SeedRoleWithEffectAsync(org.TenantId, org.MemberId, PermissionEffect.Deny, PermissionKeysAuth.InvitationsSend);

        (await SendAsync(HttpMethod.Get, "/api/members", org.MemberToken)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Endpoint_TenantAdminWithDenyInTheirTenant_Returns200()
    {
        var org = await SeedOrganizationAsync();
        await SeedRoleWithEffectAsync(org.TenantId, org.AdminId, PermissionEffect.Deny, PermissionKeysAuth.MembersRead);

        (await SendAsync(HttpMethod.Get, "/api/members", org.AdminToken)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Me_MemberWithDeny_ListsDeniedKeysAndLeavesThemOutOfPermissions()
    {
        var org = await SeedOrganizationAsync();
        await GrantPermissionsAsync(org, org.MemberId, PermissionKeysAuth.MembersRead, PermissionKeysAuth.InvitationsSend);
        await SeedRoleWithEffectAsync(org.TenantId, org.MemberId, PermissionEffect.Deny, PermissionKeysAuth.InvitationsSend);

        var me = await BodyAsync(await SendAsync(HttpMethod.Get, "/auth/me", org.MemberToken));

        me.GetProperty("allPermissions").GetBoolean().Should().BeFalse();
        me.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).Should().Equal(PermissionKeysAuth.MembersRead);
        me.GetProperty("deniedPermissions").EnumerateArray().Select(p => p.GetString()).Should().Equal(PermissionKeysAuth.InvitationsSend);
    }

    [Fact]
    public async Task Me_TenantAdmin_NoDeniedKeys()
    {
        var org = await SeedOrganizationAsync();
        await SeedRoleWithEffectAsync(org.TenantId, org.AdminId, PermissionEffect.Deny, PermissionKeysAuth.MembersRead);

        var me = await BodyAsync(await SendAsync(HttpMethod.Get, "/auth/me", org.AdminToken));

        me.GetProperty("allPermissions").GetBoolean().Should().BeTrue();
        me.GetProperty("deniedPermissions").GetArrayLength().Should().Be(0);
    }

    // ── Hierarchy on real tenants ─────────────────────────────────

    [Fact]
    public async Task HierarchyCheck_ParentAdmin_AllowedInChildAndGrandchild()
    {
        var (acme, west, caseTenant) = await SeedHierarchyAsync();
        var aliceId = await SeedMemberOfAsync(acme);
        await AssignRoleToUserAsync(aliceId, await SeedRoleAsync(acme, AuthRoleNames.TenantAdmin, isSystem: true), acme);

        (await CheckAsync(aliceId, PermissionKeysAuth.SettingsManageTenant, west)).Should().BeTrue();
        (await CheckAsync(aliceId, PermissionKeysAuth.SettingsManageTenant, caseTenant)).Should().BeTrue();
    }

    [Fact]
    public async Task HierarchyCheck_ParentAdmin_ChildDeny_Refused()
    {
        var (acme, west, caseTenant) = await SeedHierarchyAsync();
        var aliceId = await SeedMemberOfAsync(acme);
        await AssignRoleToUserAsync(aliceId, await SeedRoleAsync(acme, AuthRoleNames.TenantAdmin, isSystem: true), acme);
        await SeedMembershipAsync(aliceId, west);
        await SeedRoleWithEffectAsync(west, aliceId, PermissionEffect.Deny, PermissionKeysAuth.SettingsManageTenant);

        (await CheckAsync(aliceId, PermissionKeysAuth.SettingsManageTenant, acme)).Should().BeTrue();
        (await CheckAsync(aliceId, PermissionKeysAuth.SettingsManageTenant, west)).Should().BeFalse();
        (await CheckAsync(aliceId, PermissionKeysAuth.SettingsManageTenant, caseTenant)).Should().BeFalse();
        (await CheckAsync(aliceId, PermissionKeysAuth.MembersRead, west)).Should().BeTrue("only the denied key is refused");
    }

    [Fact]
    public async Task HierarchyCheck_ParentDeny_ChildAllow_Refused()
    {
        var (acme, west, _) = await SeedHierarchyAsync();
        var bobId = await SeedMemberOfAsync(acme);
        await SeedRoleWithEffectAsync(acme, bobId, PermissionEffect.Deny, PermissionKeysAuth.MembersRead);
        await SeedMembershipAsync(bobId, west);
        await SeedRoleWithEffectAsync(west, bobId, PermissionEffect.Allow, PermissionKeysAuth.MembersRead);

        (await CheckAsync(bobId, PermissionKeysAuth.MembersRead, west)).Should().BeFalse();
    }

    [Fact]
    public async Task HierarchyCheck_PlainMemberOfChild_DoesNotReachTheParent()
    {
        var (acme, west, _) = await SeedHierarchyAsync();
        var carolId = await SeedMemberOfAsync(west);
        await SeedRoleWithEffectAsync(west, carolId, PermissionEffect.Allow, PermissionKeysAuth.MembersRead);

        (await CheckAsync(carolId, PermissionKeysAuth.MembersRead, west)).Should().BeTrue();
        (await CheckAsync(carolId, PermissionKeysAuth.MembersRead, acme)).Should().BeFalse();
    }

    // ── Helpers ───────────────────────────────────────────────────

    private async Task<(Guid Acme, Guid West, Guid Case)> SeedHierarchyAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var acme = await SeedTenantAsync($"Acme {suffix}", $"acme-{suffix}");
        var west = await SeedTenantAsync($"Acme West {suffix}", $"acme-west-{suffix}");
        var caseTenant = await SeedTenantAsync($"Case {suffix}", $"case-{suffix}");

        await using var context = Fixture.CreateAuthDbContext();
        await context.Tenants.Where(t => t.Id == west).ExecuteUpdateAsync(s => s.SetProperty(t => t.ParentTenantId, acme));
        await context.Tenants.Where(t => t.Id == caseTenant).ExecuteUpdateAsync(s => s.SetProperty(t => t.ParentTenantId, west));
        return (acme, west, caseTenant);
    }

    private async Task<Guid> SeedMemberOfAsync(Guid tenantId)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var userId = await SeedUserAsync($"kc-deny-{suffix}", $"deny-{suffix}@example.com");
        await SeedMembershipAsync(userId, tenantId);
        return userId;
    }

    /// <summary>A new role in the tenant, held by the user, whose one policy has the effect on the keys.</summary>
    private async Task SeedRoleWithEffectAsync(Guid tenantId, Guid userId, PermissionEffect effect, params string[] keys)
    {
        var roleId = await SeedRoleAsync(tenantId, $"{effect} {Guid.NewGuid():N}");
        await using (var context = Fixture.CreateAuthDbContext())
        {
            var policy = new Policy { Name = $"{effect} {Guid.NewGuid():N}", OwnerLevelId = GroundUp.Tests.Integration.Scopes.TestLevels.TenantId, OwnerScopeId = tenantId };
            context.Policies.Add(policy);
            foreach (var key in keys)
            {
                context.Set<PolicyPermission>().Add(new PolicyPermission
                {
                    Policy = policy,
                    PermissionId = await EnsurePermissionAsync(key),
                    Effect = effect
                });
            }

            context.Set<RolePolicy>().Add(new RolePolicy { RoleId = roleId, Policy = policy });
            await context.SaveChangesAsync();
        }

        await AssignRoleToUserAsync(userId, roleId, tenantId);
    }

    private async Task<bool> CheckAsync(Guid userId, string key, Guid tenantId)
    {
        using var scope = Fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IPermissionService>()
            .HasPermissionAtScopeAsync(userId, key, new GroundUp.Core.Scopes.ScopeRef(GroundUp.Tests.Integration.Scopes.TestLevels.TenantId, tenantId));
    }
}
