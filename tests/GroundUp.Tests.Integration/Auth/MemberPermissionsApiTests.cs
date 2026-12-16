using System.Net;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Tests.Host.Permissions;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-103 task 4 through the sample app: <c>GET /api/members/{userId}</c>, the explanation
/// <c>GET /api/members/{userId}/permissions</c>, and the hold checks on changes that lift a Deny
/// (removing a role, removing a member, detaching a policy).
/// </summary>
[Collection("AuthFlow")]
public sealed class MemberPermissionsApiTests : AdminApiTestBase
{
    // Enum values as serialized
    private const int Allowed = 0;
    private const int Denied = 1;
    private const int NotGranted = 2;
    private const int ReasonTenantAdmin = 1;
    private const int ReasonPolicy = 2;
    private const int ReasonNone = 3;

    public MemberPermissionsApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    // ── One member ────────────────────────────────────────────────

    [Fact]
    public async Task GetMember_ReturnsTheListRow()
    {
        var org = await SeedOrganizationAsync();

        var member = await DataAsync(await SendAsync(HttpMethod.Get, $"/api/members/{org.MemberId}", org.AdminToken));

        member.GetProperty("userId").GetGuid().Should().Be(org.MemberId);
        member.GetProperty("email").GetString().Should().Be($"amember-{org.Suffix}@example.com");
        member.GetProperty("roles").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task GetMember_NotAMember_404()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();

        (await SendAsync(HttpMethod.Get, $"/api/members/{other.MemberId}", org.AdminToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetMember_WithoutMembersRead_403()
    {
        var org = await SeedOrganizationAsync();

        var response = await SendAsync(HttpMethod.Get, $"/api/members/{org.AdminId}", org.MemberToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorCodeAsync(response)).Should().Be("PERMISSION_REQUIRED");
    }

    // ── Explanation ───────────────────────────────────────────────

    [Fact]
    public async Task Permissions_MemberWithAllowAndDeny_OutcomesReasonsAndSources()
    {
        var org = await SeedOrganizationAsync();
        await SeedRoleWithEffectsAsync(org.TenantId, org.MemberId, "Editor", "Editors",
            (PermissionKeysAuth.MembersRead, PermissionEffect.Allow), (PermissionKeysAuth.InvitationsCreate, PermissionEffect.Allow));
        await SeedRoleWithEffectsAsync(org.TenantId, org.MemberId, "Auditor", "No invites",
            (PermissionKeysAuth.InvitationsCreate, PermissionEffect.Deny));

        var rows = await RowsAsync(org.AdminToken, org.MemberId, "pageSize=100");

        var read = rows[PermissionKeysAuth.MembersRead];
        read.GetProperty("effect").GetInt32().Should().Be(Allowed);
        read.GetProperty("reason").GetInt32().Should().Be(ReasonPolicy);
        Source(read).GetProperty("policyName").GetString().Should().Be("Editors");

        var invite = rows[PermissionKeysAuth.InvitationsCreate];
        invite.GetProperty("effect").GetInt32().Should().Be(Denied);
        var deny = Source(invite);
        deny.GetProperty("policyName").GetString().Should().Be("No invites");
        deny.GetProperty("roleName").GetString().Should().Be("Auditor");
        deny.GetProperty("tenantName").GetString().Should().StartWith("Admin Org");
        deny.GetProperty("applies").GetBoolean().Should().BeTrue();

        var other = rows[PermissionKeysAuth.RolesUpdate];
        other.GetProperty("effect").GetInt32().Should().Be(NotGranted);
        other.GetProperty("reason").GetInt32().Should().Be(ReasonNone);
        rows.Keys.Should().NotContain(TestHostPermissions.SystemOnlyKey, "System-only keys are not listed");
    }

    [Fact]
    public async Task Permissions_TenantAdmin_ReasonTenantAdmin()
    {
        var org = await SeedOrganizationAsync();

        var rows = await RowsAsync(org.AdminToken, org.AdminId, "pageSize=100");

        rows[PermissionKeysAuth.RolesUpdate].GetProperty("reason").GetInt32().Should().Be(ReasonTenantAdmin);
    }

    [Fact]
    public async Task Permissions_FilterSortAndPagingHeaders()
    {
        var org = await SeedOrganizationAsync();
        await SeedRoleWithEffectsAsync(org.TenantId, org.MemberId, "Auditor", "No invites",
            (PermissionKeysAuth.InvitationsCreate, PermissionEffect.Deny));

        var response = await SendAsync(HttpMethod.Get, $"/api/members/{org.MemberId}/permissions?filters[effect]=Denied", org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.GetValues("X-Total-Count").Single().Should().Be("1");
        (await DataAsync(response)).GetProperty("items").EnumerateArray().Single()
            .GetProperty("key").GetString().Should().Be(PermissionKeysAuth.InvitationsCreate);

        var byKeyDesc = (await DataAsync(await SendAsync(HttpMethod.Get,
                $"/api/members/{org.MemberId}/permissions?filters[module]=auth&sortBy=key%20desc&pageSize=2", org.AdminToken)))
            .GetProperty("items").EnumerateArray().Select(i => i.GetProperty("key").GetString()).ToList();
        byKeyDesc.Should().HaveCount(2).And.BeInDescendingOrder(StringComparer.Ordinal);
    }

    [Fact]
    public async Task Permissions_WithoutPermissionsRead_403()
    {
        var org = await SeedOrganizationAsync();
        await GrantPermissionsAsync(org, org.MemberId, PermissionKeysAuth.MembersRead);

        var response = await SendAsync(HttpMethod.Get, $"/api/members/{org.AdminId}/permissions", org.MemberToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorsAsync(response)).Should().Equal(PermissionKeysAuth.PermissionsRead);
    }

    [Fact]
    public async Task Permissions_NotAMember_404()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();

        (await SendAsync(HttpMethod.Get, $"/api/members/{other.MemberId}/permissions", org.AdminToken))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Permissions_ChildTenant_ExplainsTheChainWithTheChildsDeny()
    {
        var org = await SeedOrganizationAsync();
        var child = await SeedChildTenantAsync(org.TenantId, "West");
        // The org's admin, as a plain member of the child with a Deny there
        await SeedMembershipAsync(org.AdminId, child);
        await SeedRoleWithEffectsAsync(child, org.AdminId, "Member", "No settings",
            (PermissionKeysAuth.SettingsUpdate, PermissionEffect.Deny));

        var rows = await RowsAsync(org.AdminToken, org.AdminId, $"tenantId={child}&pageSize=100");

        var settings = rows[PermissionKeysAuth.SettingsUpdate];
        settings.GetProperty("effect").GetInt32().Should().Be(Denied);
        Source(settings).GetProperty("tenantName").GetString().Should().StartWith("West");
        rows[PermissionKeysAuth.MembersRead].GetProperty("reason").GetInt32().Should().Be(ReasonTenantAdmin, "the parent's admin rights flow down");

        // In the org itself the child's Deny does not apply
        (await RowsAsync(org.AdminToken, org.AdminId, "pageSize=100"))[PermissionKeysAuth.SettingsUpdate]
            .GetProperty("effect").GetInt32().Should().Be(Allowed);
    }

    [Fact]
    public async Task Permissions_TenantOutsideTheSubtree_404()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();

        (await SendAsync(HttpMethod.Get, $"/api/members/{org.MemberId}/permissions?tenantId={other.TenantId}", org.AdminToken))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ── Lifting a Deny ────────────────────────────────────────────

    [Fact]
    public async Task RemoveRole_RoleDeniesAKeyTheCallerLacks_PermissionNotHeld()
    {
        var org = await SeedOrganizationAsync();
        var (managerId, managerToken) = await SeedManagerAsync(org, PermissionKeysAuth.RolesAssign);
        var roleId = await SeedRoleWithEffectsAsync(org.TenantId, org.MemberId, "Restricted", "No billing",
            (PermissionKeysAuth.MembersDelete, PermissionEffect.Deny));

        var response = await SendAsync(HttpMethod.Delete, $"/api/members/{org.MemberId}/roles/{roleId}", managerToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, managerId.ToString());
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.PermissionNotHeld);
        (await ErrorsAsync(response)).Should().Equal(PermissionKeysAuth.MembersDelete);

        // The TenantAdmin holds everything
        (await SendAsync(HttpMethod.Delete, $"/api/members/{org.MemberId}/roles/{roleId}", org.AdminToken))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RemoveMember_RoleDeniesAKeyTheCallerLacks_PermissionNotHeld()
    {
        var org = await SeedOrganizationAsync();
        var (_, managerToken) = await SeedManagerAsync(org, PermissionKeysAuth.MembersDelete, PermissionKeysAuth.RolesAssign);
        await SeedRoleWithEffectsAsync(org.TenantId, org.MemberId, "Restricted", "No exports",
            (PermissionKeysAuth.PoliciesUpdate, PermissionEffect.Deny));

        var response = await SendAsync(HttpMethod.Delete, $"/api/members/{org.MemberId}", managerToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.PermissionNotHeld);
        (await ErrorsAsync(response)).Should().Equal(PermissionKeysAuth.PoliciesUpdate);
    }

    [Fact]
    public async Task DetachPolicy_PolicyDeniesAKeyTheCallerLacks_PermissionNotHeld()
    {
        var org = await SeedOrganizationAsync();
        var (_, managerToken) = await SeedManagerAsync(org, PermissionKeysAuth.RolePoliciesCreate, PermissionKeysAuth.RolePoliciesDelete);
        var roleId = await SeedRoleAsync(org.TenantId, "Limited");
        var policyId = await SeedPolicyAsync(org.TenantId, "No members", (PermissionKeysAuth.MembersDelete, PermissionEffect.Deny));
        (await SendAsync(HttpMethod.Post, $"/api/roles/{roleId}/policies/{policyId}", managerToken))
            .StatusCode.Should().Be(HttpStatusCode.Created, "attaching a Deny needs no hold");

        var response = await SendAsync(HttpMethod.Delete, $"/api/roles/{roleId}/policies/{policyId}", managerToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.PermissionNotHeld);
        (await ErrorsAsync(response)).Should().Equal(PermissionKeysAuth.MembersDelete);
    }

    // ── Helpers ───────────────────────────────────────────────────

    private async Task<Dictionary<string, JsonElement>> RowsAsync(string token, Guid userId, string query)
    {
        // The fixture does not run the permission seeder: make sure the keys looked up are in the catalogue
        foreach (var key in new[]
                 {
                     PermissionKeysAuth.MembersRead, PermissionKeysAuth.InvitationsCreate, PermissionKeysAuth.RolesUpdate,
                     PermissionKeysAuth.SettingsUpdate, TestHostPermissions.SystemOnlyKey
                 })
        {
            await EnsurePermissionAsync(key);
        }

        var response = await SendAsync(HttpMethod.Get, $"/api/members/{userId}/permissions?{query}", token);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("items").EnumerateArray()
            .ToDictionary(i => i.GetProperty("key").GetString()!, i => i.Clone());
    }

    private static JsonElement Source(JsonElement row) => row.GetProperty("sources").EnumerateArray().Single();

    private async Task<(Guid Id, string Token)> SeedManagerAsync(Organization org, params string[] keys)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var userId = await SeedUserAsync($"kc-mgr-{suffix}", $"mgr-{suffix}@example.com");
        await SeedMembershipAsync(userId, org.TenantId);
        await GrantPermissionsAsync(org, userId, keys);
        return (userId, Fixture.GenerateTestToken(userId, org.TenantId));
    }

    private async Task<Guid> SeedChildTenantAsync(Guid parentId, string name)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var child = await SeedTenantAsync($"{name} {suffix}", $"{name.ToLowerInvariant()}-{suffix}");
        await using var context = Fixture.CreateAuthDbContext();
        await context.Tenants.Where(t => t.Id == child).ExecuteUpdateAsync(s => s.SetProperty(t => t.ParentTenantId, parentId));
        return child;
    }

    private async Task<Guid> SeedPolicyAsync(Guid tenantId, string name, params (string Key, PermissionEffect Effect)[] permissions)
    {
        await using var context = Fixture.CreateAuthDbContext();
        var policy = new Policy { Name = $"{name} {Guid.NewGuid():N}", OwnerLevelId = GroundUp.Tests.Integration.Scopes.TestLevels.TenantId, OwnerScopeId = tenantId };
        context.Policies.Add(policy);
        foreach (var (key, effect) in permissions)
        {
            context.Set<PolicyPermission>().Add(new PolicyPermission { Policy = policy, PermissionId = await EnsurePermissionAsync(key), Effect = effect });
        }

        await context.SaveChangesAsync();
        return policy.Id;
    }

    /// <summary>A new role in the tenant, held by the user, with one policy named <paramref name="policyName"/>.</summary>
    private async Task<Guid> SeedRoleWithEffectsAsync(
        Guid tenantId, Guid userId, string roleName, string policyName, params (string Key, PermissionEffect Effect)[] permissions)
    {
        var roleId = await SeedRoleAsync(tenantId, $"{roleName}");
        await using (var context = Fixture.CreateAuthDbContext())
        {
            var policy = new Policy { Name = policyName, OwnerLevelId = GroundUp.Tests.Integration.Scopes.TestLevels.TenantId, OwnerScopeId = tenantId };
            context.Policies.Add(policy);
            foreach (var (key, effect) in permissions)
            {
                context.Set<PolicyPermission>().Add(new PolicyPermission { Policy = policy, PermissionId = await EnsurePermissionAsync(key), Effect = effect });
            }

            context.Set<RolePolicy>().Add(new RolePolicy { RoleId = roleId, Policy = policy });
            await context.SaveChangesAsync();
        }

        await AssignRoleToUserAsync(userId, roleId, tenantId);
        return roleId;
    }
}
