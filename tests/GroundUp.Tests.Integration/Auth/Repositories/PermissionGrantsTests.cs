using FluentAssertions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Auth.Repositories;

/// <summary>
/// GU-103 and GU-105: the policy permission effect column and the grants query
/// (<see cref="IUserRoleRepository.GetScopedGrantsAsync"/>) against real Postgres, through the tenant
/// bridge's repositories. Membership, scope and built-in cases are in
/// <see cref="ScopedMembershipAndGrantRepositoryTests"/>.
/// </summary>
[Collection("AuthPostgres")]
public sealed class PermissionGrantsTests : AuthIntegrationTestBase
{
    public PermissionGrantsTests(AuthPostgresFixture fixture) : base(fixture) { }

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
    public async Task GetScopedGrantsAsync_RoleWithPoliciesAndEffects_ReturnsOneRowPerPermission()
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

        var result = await CreateUserRoleRepository(tenantId).GetScopedGrantsAsync(userId, [tenantId]);

        result.Success.Should().BeTrue();
        result.Data!.Select(Row).Should().BeEquivalentTo(new[]
        {
            (tenantId, roleId, "Editor", (Guid?)readers, "Readers", "gu103.docs.read", (PermissionEffect?)PermissionEffect.Allow),
            (tenantId, roleId, "Editor", (Guid?)readers, "Readers", "gu103.docs.write", (PermissionEffect?)PermissionEffect.Allow),
            (tenantId, roleId, "Editor", (Guid?)limits, "Limits", "gu103.docs.write", (PermissionEffect?)PermissionEffect.Deny)
        });
        result.Data.Should().OnlyContain(g => !g.IsBuiltIn);
    }

    [Fact]
    public async Task GetScopedGrantsAsync_PolicyWithoutPermissions_ReturnsPolicyRowWithoutKey()
    {
        var tenantId = await SeedTenantAsync("Empty", Slug("empty"));
        var userId = await SeedActiveUserAsync(tenantId);
        var roleId = await SeedRoleAsync(tenantId, "Viewer", userId);
        var policyId = await SeedPolicyAsync(tenantId, "Nothing");
        await AttachAsync(tenantId, roleId, policyId);

        var result = await CreateUserRoleRepository(tenantId).GetScopedGrantsAsync(userId, [tenantId]);

        result.Data!.Select(Row).Should().ContainSingle().Which.Should().Be(
            (tenantId, roleId, "Viewer", (Guid?)policyId, (string?)"Nothing", (string?)null, (PermissionEffect?)null));
    }

    [Fact]
    public async Task GetScopedGrantsAsync_SameRoleFromTwoSources_ReturnsEachRowOnce()
    {
        var tenantId = await SeedTenantAsync("Twice", Slug("twice"));
        var userId = await SeedActiveUserAsync(tenantId);
        var roleId = await SeedRoleAsync(tenantId, "Editor", userId);
        await CreateUserRoleRepository(tenantId).AddAsync(
            new UserRoleDto(Guid.Empty, userId, roleId, tenantId, Source: RoleAssignmentSource.Invitation));
        var policyId = await SeedPolicyAsync(tenantId, "Readers");
        await LinkAsync(policyId, "gu103.twice.read", PermissionEffect.Allow);
        await AttachAsync(tenantId, roleId, policyId);

        var result = await CreateUserRoleRepository(tenantId).GetScopedGrantsAsync(userId, [tenantId]);

        result.Data.Should().ContainSingle().Which.PermissionKey.Should().Be("gu103.twice.read");
    }

    [Fact]
    public async Task GetScopedGrantsAsync_SeveralTenants_ReturnsGrantsOfEachAndNoOthers()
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

        var result = await CreateUserRoleRepository(parent).GetScopedGrantsAsync(userId, [child, parent]);

        result.Data!.Select(g => (g.ScopeId, g.RoleId)).Should().BeEquivalentTo(new[] { (parent, parentRole), (child, childRole) });
    }

    [Fact]
    public async Task GetScopedGrantsAsync_DeletedTenant_IsIgnored()
    {
        // A deleted tenant stays in its children's chains (the Tenant hierarchy keeps it), so the
        // grants query is what leaves its assignments out
        var tenantId = await SeedTenantAsync("Gone", Slug("gone"));
        var userId = await SeedActiveUserAsync(tenantId);
        await SeedRoleAsync(tenantId, "Editor", userId);
        await DbContext.Tenants.IgnoreQueryFilters().Where(t => t.Id == tenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsDeleted, true));

        var result = await CreateUserRoleRepository(tenantId).GetScopedGrantsAsync(userId, [tenantId]);

        result.Data.Should().BeEmpty();
    }

    // ── Helpers ───────────────────────────────────────────────────

    private static (Guid, Guid, string, Guid?, string?, string?, PermissionEffect?) Row(ScopedGrantDto g)
        => (g.ScopeId, g.RoleId, g.RoleName, g.PolicyId, g.PolicyName, g.PermissionKey, g.Effect);

    private static string Slug(string label) => $"gu103-{label}-{Guid.NewGuid():N}";

    private async Task<Guid> SeedActiveUserAsync(Guid tenantId)
    {
        var userId = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"u-{Guid.NewGuid():N}@test.com");
        await SeedMembershipAsync(userId, tenantId);
        return userId;
    }

    private async Task<Guid> SeedRoleAsync(Guid tenantId, string name, Guid holderId)
    {
        var role = await CreateRoleRepository(tenantId).AddAsync(
            new RoleDto(Guid.Empty, name, null, RoleType.Application, tenantId, false));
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
