using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Data.Postgres;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Auth.Repositories;

/// <summary>
/// GU-103 task 1: the policy permission effect column, the grants query
/// (<see cref="IUserRoleRepository.GetGrantsAsync"/>) and the tenant chain query
/// (<see cref="ITenantAncestryQuery"/>) against real Postgres.
/// </summary>
[Collection("AuthPostgres")]
public sealed class PermissionGrantsAndChainTests : AuthIntegrationTestBase
{
    public PermissionGrantsAndChainTests(AuthPostgresFixture fixture) : base(fixture) { }

    // ── Effect column ─────────────────────────────────────────────

    [Fact]
    public async Task Migration_LinkInsertedWithoutEffect_IsAllow()
    {
        var tenantId = await SeedTenantAsync("Eff", Slug("eff"));
        var policyId = await SeedPolicyAsync(tenantId, "Plain");
        var permissionId = await SeedPermissionAsync("gu103.migration.read", "Read", "gu103");

        // As data written before the column existed: no Effect value given
        await DbContext.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "AuthPolicyPermissions" ("Id", "PolicyId", "PermissionId", "CreatedAt")
            VALUES ({Guid.NewGuid()}, {policyId}, {permissionId}, {DateTime.UtcNow})
            """);

        await using var verify = Fixture.CreateContext();
        var link = await verify.PolicyPermissions.SingleAsync(pp => pp.PolicyId == policyId);
        link.Effect.Should().Be(PermissionEffect.Allow);
    }

    // ── Grants ────────────────────────────────────────────────────

    [Fact]
    public async Task GetGrantsAsync_RoleWithPoliciesAndEffects_ReturnsOneRowPerPermission()
    {
        var tenantId = await SeedTenantAsync("Grants", Slug("grants"));
        var userId = await SeedActiveUserAsync(tenantId);
        var roleId = await SeedRoleAsync(tenantId, "Editor", userId);
        var readers = await SeedPolicyAsync(tenantId, "Readers");
        var limits = await SeedPolicyAsync(tenantId, "Limits");
        await LinkAsync(readers, "gu103.docs.read", PermissionEffect.Allow);
        await LinkAsync(readers, "gu103.docs.write", PermissionEffect.Allow);
        await LinkAsync(limits, "gu103.docs.write", PermissionEffect.Deny);
        await AttachAsync(tenantId, roleId, readers);
        await AttachAsync(tenantId, roleId, limits);

        var result = await CreateUserRoleRepository(tenantId).GetGrantsAsync(userId, [tenantId]);

        result.Success.Should().BeTrue();
        result.Data.Should().BeEquivalentTo(new[]
        {
            new PermissionGrantDto(tenantId, roleId, "Editor", readers, "Readers", "gu103.docs.read", PermissionEffect.Allow),
            new PermissionGrantDto(tenantId, roleId, "Editor", readers, "Readers", "gu103.docs.write", PermissionEffect.Allow),
            new PermissionGrantDto(tenantId, roleId, "Editor", limits, "Limits", "gu103.docs.write", PermissionEffect.Deny)
        });
    }

    [Fact]
    public async Task GetGrantsAsync_RoleWithoutPolicies_ReturnsRoleRowWithoutKey()
    {
        var tenantId = await SeedTenantAsync("Admin", Slug("admin"));
        var userId = await SeedActiveUserAsync(tenantId);
        var roleId = await SeedRoleAsync(tenantId, AuthRoleNames.TenantAdmin, userId);

        var result = await CreateUserRoleRepository(tenantId).GetGrantsAsync(userId, [tenantId]);

        result.Data.Should().ContainSingle().Which.Should().Be(
            new PermissionGrantDto(tenantId, roleId, AuthRoleNames.TenantAdmin, null, null, null, null));
    }

    [Fact]
    public async Task GetGrantsAsync_PolicyWithoutPermissions_ReturnsPolicyRowWithoutKey()
    {
        var tenantId = await SeedTenantAsync("Empty", Slug("empty"));
        var userId = await SeedActiveUserAsync(tenantId);
        var roleId = await SeedRoleAsync(tenantId, "Viewer", userId);
        var policyId = await SeedPolicyAsync(tenantId, "Nothing");
        await AttachAsync(tenantId, roleId, policyId);

        var result = await CreateUserRoleRepository(tenantId).GetGrantsAsync(userId, [tenantId]);

        result.Data.Should().ContainSingle().Which.Should().Be(
            new PermissionGrantDto(tenantId, roleId, "Viewer", policyId, "Nothing", null, null));
    }

    [Fact]
    public async Task GetGrantsAsync_SameRoleFromTwoSources_ReturnsEachRowOnce()
    {
        var tenantId = await SeedTenantAsync("Twice", Slug("twice"));
        var userId = await SeedActiveUserAsync(tenantId);
        var roleId = await SeedRoleAsync(tenantId, "Editor", userId);
        await CreateUserRoleRepository(tenantId).AddAsync(
            new UserRoleDto(Guid.Empty, userId, roleId, tenantId, Source: RoleAssignmentSource.Invitation));
        var policyId = await SeedPolicyAsync(tenantId, "Readers");
        await LinkAsync(policyId, "gu103.twice.read", PermissionEffect.Allow);
        await AttachAsync(tenantId, roleId, policyId);

        var result = await CreateUserRoleRepository(tenantId).GetGrantsAsync(userId, [tenantId]);

        result.Data.Should().ContainSingle().Which.PermissionKey.Should().Be("gu103.twice.read");
    }

    [Fact]
    public async Task GetGrantsAsync_PendingMembership_ReturnsNothing()
    {
        var tenantId = await SeedTenantAsync("Pending", Slug("pending"));
        var userId = await SeedPendingUserAsync($"p-{Guid.NewGuid():N}@test.com");
        await SeedMembershipAsync(userId, tenantId, MembershipStatus.Pending);
        await SeedRoleAsync(tenantId, "Editor", userId);

        var result = await CreateUserRoleRepository(tenantId).GetGrantsAsync(userId, [tenantId]);

        result.Data.Should().BeEmpty("a pending member's roles have no effect");
    }

    [Fact]
    public async Task GetGrantsAsync_PolicyOfAnotherTenant_IsIgnored()
    {
        var tenantId = await SeedTenantAsync("Own", Slug("own"));
        var otherTenantId = await SeedTenantAsync("Other", Slug("other"));
        var userId = await SeedActiveUserAsync(tenantId);
        var roleId = await SeedRoleAsync(tenantId, "Editor", userId);
        var foreignPolicy = await SeedPolicyAsync(otherTenantId, "Foreign");
        await LinkAsync(foreignPolicy, "gu103.foreign.read", PermissionEffect.Allow);

        // Hand-edited data: a link to another tenant's policy (the repository refuses to create one)
        DbContext.RolePolicies.Add(new RolePolicy { RoleId = roleId, PolicyId = foreignPolicy });
        await DbContext.SaveChangesAsync();

        var result = await CreateUserRoleRepository(tenantId).GetGrantsAsync(userId, [tenantId]);

        result.Data.Should().ContainSingle().Which.PolicyId.Should().BeNull();
    }

    [Fact]
    public async Task GetGrantsAsync_SeveralTenants_ReturnsGrantsOfEachAndNoOthers()
    {
        var parent = await SeedTenantAsync("Parent", Slug("parent"));
        var child = await SeedTenantAsync("Child", Slug("child"), parent);
        var unrelated = await SeedTenantAsync("Unrelated", Slug("unrelated"));
        var userId = await SeedActiveUserAsync(parent);
        await SeedMembershipAsync(userId, child);
        await SeedMembershipAsync(userId, unrelated);
        var parentRole = await SeedRoleAsync(parent, "ParentRole", userId);
        var childRole = await SeedRoleAsync(child, "ChildRole", userId);
        await SeedRoleAsync(unrelated, "UnrelatedRole", userId);

        var result = await CreateUserRoleRepository(parent).GetGrantsAsync(userId, [child, parent]);

        result.Data!.Select(g => (g.TenantId, g.RoleId)).Should().BeEquivalentTo(new[] { (parent, parentRole), (child, childRole) });
    }

    [Fact]
    public async Task GetGrantsAsync_DeletedTenant_IsIgnored()
    {
        var tenantId = await SeedTenantAsync("Gone", Slug("gone"));
        var userId = await SeedActiveUserAsync(tenantId);
        await SeedRoleAsync(tenantId, "Editor", userId);
        await DbContext.Tenants.IgnoreQueryFilters().Where(t => t.Id == tenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsDeleted, true));

        var result = await CreateUserRoleRepository(tenantId).GetGrantsAsync(userId, [tenantId]);

        result.Data.Should().BeEmpty();
    }

    [Fact]
    public async Task GetGrantsAsync_NoTenants_ReturnsNothing()
    {
        var result = await CreateUserRoleRepository(Guid.NewGuid()).GetGrantsAsync(Guid.NewGuid(), []);

        result.Success.Should().BeTrue();
        result.Data.Should().BeEmpty();
    }

    // ── Tenant chain ──────────────────────────────────────────────

    [Fact]
    public async Task GetChainAsync_ThreeLevels_ReturnsTenantThenParents()
    {
        var top = await SeedTenantAsync("Top", Slug("top"));
        var middle = await SeedTenantAsync("Middle", Slug("middle"), top);
        var leaf = await SeedTenantAsync("Leaf", Slug("leaf"), middle);

        var result = await CreateAncestryQuery().GetChainAsync(leaf);

        result.Success.Should().BeTrue();
        result.Data!.TenantIds.Should().Equal(leaf, middle, top);
        result.Data.IsComplete.Should().BeTrue();
    }

    [Fact]
    public async Task GetChainAsync_TopLevelTenant_ReturnsItself()
    {
        var top = await SeedTenantAsync("Alone", Slug("alone"));

        var result = await CreateAncestryQuery().GetChainAsync(top);

        result.Data!.TenantIds.Should().Equal(top);
        result.Data.IsComplete.Should().BeTrue();
    }

    [Fact]
    public async Task GetChainAsync_UnknownTenant_ReturnsEmptyCompleteChain()
    {
        var result = await CreateAncestryQuery().GetChainAsync(Guid.NewGuid());

        result.Data!.TenantIds.Should().BeEmpty();
        result.Data.IsComplete.Should().BeTrue();
    }

    [Fact]
    public async Task GetChainAsync_DeletedParent_StaysInChain()
    {
        var top = await SeedTenantAsync("DeletedTop", Slug("deltop"));
        var leaf = await SeedTenantAsync("Leaf", Slug("delleaf"), top);
        await DbContext.Tenants.IgnoreQueryFilters().Where(t => t.Id == top)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsDeleted, true));

        var result = await CreateAncestryQuery().GetChainAsync(leaf);

        result.Data!.TenantIds.Should().Equal(leaf, top);
    }

    [Fact]
    public async Task GetChainAsync_Cycle_StopsAtMaxDepthAndIsIncomplete()
    {
        var a = await SeedTenantAsync("CycleA", Slug("cyca"));
        var b = await SeedTenantAsync("CycleB", Slug("cycb"), a);

        // Hand-edited data: a's parent is b, b's parent is a
        await DbContext.Tenants.Where(t => t.Id == a)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ParentTenantId, b));

        var result = await CreateAncestryQuery().GetChainAsync(a);

        result.Data!.TenantIds.Should().HaveCount(ITenantAncestryQuery.MaxDepth);
        result.Data.IsComplete.Should().BeFalse();
    }

    [Fact]
    public async Task GetChainAsync_ExactlyMaxDepth_IsComplete()
    {
        Guid? parent = null;
        var ids = new List<Guid>();
        for (var i = 0; i < ITenantAncestryQuery.MaxDepth; i++)
        {
            var id = await SeedTenantAsync($"Deep{i}", Slug($"deep{i}"), parent);
            ids.Add(id);
            parent = id;
        }

        var result = await CreateAncestryQuery().GetChainAsync(ids[^1]);

        result.Data!.TenantIds.Should().Equal(Enumerable.Reverse(ids));
        result.Data.IsComplete.Should().BeTrue();
    }

    // ── Helpers ───────────────────────────────────────────────────

    private static string Slug(string label) => $"gu103-{label}-{Guid.NewGuid():N}";

    private TenantAncestryQuery CreateAncestryQuery() => new(DbContext);

    private async Task<Guid> SeedActiveUserAsync(Guid tenantId)
    {
        var userId = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"u-{Guid.NewGuid():N}@test.com");
        await SeedMembershipAsync(userId, tenantId);
        return userId;
    }

    private async Task<Guid> SeedRoleAsync(Guid tenantId, string name, Guid holderId)
    {
        var role = await CreateRoleRepository(tenantId).AddAsync(
            new RoleDto(Guid.Empty, name, null, RoleType.Application, tenantId, name == AuthRoleNames.TenantAdmin));
        role.Success.Should().BeTrue(role.Message);
        var assignment = await CreateUserRoleRepository(tenantId).AddAsync(
            new UserRoleDto(Guid.Empty, holderId, role.Data!.Id, tenantId));
        assignment.Success.Should().BeTrue(assignment.Message);
        return role.Data.Id;
    }

    private async Task<Guid> SeedPolicyAsync(Guid tenantId, string name)
    {
        var policy = await CreatePolicyRepository(tenantId).AddAsync(new PolicyDto(Guid.Empty, name, null, tenantId));
        policy.Success.Should().BeTrue(policy.Message);
        return policy.Data!.Id;
    }

    private async Task LinkAsync(Guid policyId, string key, PermissionEffect effect)
    {
        var permissionId = await SeedPermissionAsync(key, key, "gu103");
        DbContext.PolicyPermissions.Add(new PolicyPermission { PolicyId = policyId, PermissionId = permissionId, Effect = effect });
        await DbContext.SaveChangesAsync();
    }

    private async Task AttachAsync(Guid tenantId, Guid roleId, Guid policyId)
    {
        var attached = await CreateRoleRepository(tenantId).AssignPolicyAsync(roleId, policyId);
        attached.Success.Should().BeTrue(attached.Message);
    }
}
