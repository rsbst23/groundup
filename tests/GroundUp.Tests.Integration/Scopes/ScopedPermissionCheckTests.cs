using FluentAssertions;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Data.Postgres.Scopes;
using GroundUp.Auth.Repositories;
using GroundUp.Auth.Repositories.Scopes;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using ProjectTracker.Api.Scopes;
using GroundUp.Services.Scopes;
using GroundUp.Tests.Integration.Auth.QueryCounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GroundUp.Tests.Integration.Scopes;

/// <summary>
/// GU-105 task 7.6: the permission check at a scope against real Postgres, with the Tenant hierarchy
/// (Top → Level1 → … → Leaf) and the sample's Workspace level (projects under Leaf; Workspace does not
/// inherit roles).
/// </summary>
[Collection("ScopeHierarchy")]
public sealed class ScopedPermissionCheckTests
{
    private readonly ScopeHierarchyFixture _fixture;

    public ScopedPermissionCheckTests(ScopeHierarchyFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task ParentTenantAdmin_CountsInAChildTenant_NotInAWorkspace()
    {
        var user = await AddUserAsync();
        await AssignAsync(user, await BuiltInAdminAsync(ScopeLevelKeys.Tenant), await TenantAsync(_fixture.Top));
        var (sut, _) = await CreateAsync();

        (await sut.HasPermissionAtScopeAsync(user, "anything", await TenantAsync(_fixture.Leaf))).Should().BeTrue(
            "Tenant inherits roles, so Top's Tenant Admin counts in Leaf");
        (await sut.HasPermissionAtScopeAsync(user, "anything", await WorkspaceAsync())).Should().BeFalse(
            "Workspace does not inherit roles: only roles assigned at the workspace count there");
    }

    [Fact]
    public async Task DenyAtAChild_RestrictsTheParentsAdminThere_NotAtTheParent()
    {
        var user = await AddUserAsync();
        var key = NewKey();
        await AssignAsync(user, await BuiltInAdminAsync(ScopeLevelKeys.Tenant), await TenantAsync(_fixture.Top));
        var limited = await RoleWithPolicyAsync(_fixture.Level1, ScopeLevelKeys.Tenant, key, PermissionEffect.Deny);
        await AssignAsync(user, limited, await TenantAsync(_fixture.Level1));
        var (sut, _) = await CreateAsync();

        (await sut.HasPermissionAtScopeAsync(user, key, await TenantAsync(_fixture.Level1))).Should().BeFalse();
        (await sut.HasPermissionAtScopeAsync(user, key, await TenantAsync(_fixture.Leaf))).Should().BeFalse("Level1's Deny is in Leaf's chain");
        (await sut.HasPermissionAtScopeAsync(user, "other.key", await TenantAsync(_fixture.Level1))).Should().BeTrue();
        (await sut.HasPermissionAtScopeAsync(user, key, await TenantAsync(_fixture.Top))).Should().BeTrue("the child's Deny does not reach the parent");
    }

    [Fact]
    public async Task WorkspaceAssignment_CountsInTheWorkspace_NotInItsTenant()
    {
        var user = await AddUserAsync();
        var key = NewKey();
        var reviewer = await RoleWithPolicyAsync(_fixture.Top, WorkspaceScopeHierarchy.Key, key, PermissionEffect.Allow);
        await AssignAsync(user, reviewer, await WorkspaceAsync());
        var (sut, _) = await CreateAsync();

        (await sut.HasPermissionAtScopeAsync(user, key, await WorkspaceAsync())).Should().BeTrue();
        (await sut.HasPermissionAtScopeAsync(user, key, await TenantAsync(_fixture.Leaf))).Should().BeFalse();
    }

    [Fact]
    public async Task SystemAdmin_HoldsEverythingInAWorkspace()
    {
        var user = await AddUserAsync();
        await AssignAsync(user, await BuiltInAdminAsync(ScopeLevelKeys.System), await SystemAsync());
        var (sut, _) = await CreateAsync();

        (await sut.HasPermissionAtScopeAsync(user, "anything", await WorkspaceAsync())).Should().BeTrue("D18");
    }

    [Fact]
    public async Task CheckAtAWorkspace_FourQueriesCold_OneWarm()
    {
        var user = await AddUserAsync();
        var key = NewKey();
        var reviewer = await RoleWithPolicyAsync(_fixture.Top, WorkspaceScopeHierarchy.Key, key, PermissionEffect.Allow);
        await AssignAsync(user, reviewer, await WorkspaceAsync());
        var (sut, counter) = await CreateAsync();
        var workspace = await WorkspaceAsync();

        (await sut.HasPermissionAtScopeAsync(user, key, workspace)).Should().BeTrue();
        var cold = counter.Count;
        counter.Reset();
        await sut.HasPermissionAtScopeAsync(user, key, workspace);

        // System Admin check, project read, recursive tenant query, grants (design §9, agreed in task 7)
        cold.Should().Be(4);
        counter.Count.Should().Be(1, "only the System Admin check is not cached");
    }

    // ── Helpers ───────────────────────────────────────────────────

    private async Task<(PermissionService Sut, CountingCommandInterceptor Counter)> CreateAsync()
    {
        var counter = new CountingCommandInterceptor();
        var auth = _fixture.CreateAuthContext(counter);
        var sample = _fixture.CreateSampleContext(counter);
        var cache = new MemoryCache(new MemoryCacheOptions());
        var chains = new ScopeChainService(
            _fixture.Levels,
            [new SystemScopeHierarchy(), new TenantScopeHierarchy(auth), new WorkspaceScopeHierarchy(sample)],
            cache,
            NullLogger<ScopeChainService>.Instance);
        var userRoles = new UserRoleRepository(auth, new NoTenant(), new AuthScopeLevels(_fixture.Levels));
        await _fixture.Levels.GetAllAsync();
        var sut = new PermissionService(
            userRoles, chains, _fixture.Levels, new FixedCurrentScope(null), cache,
            Options.Create(new AuthOptions { PermissionCacheTtlMinutes = 15 }));
        return (sut, counter);
    }

    private static string NewKey() => $"gu105.check.{Guid.NewGuid():N}";

    private async Task<ScopeRef> SystemAsync() => new(await _fixture.LevelIdAsync(ScopeLevelKeys.System), ScopeIds.System);

    private async Task<ScopeRef> TenantAsync(Guid tenantId) => new(await _fixture.LevelIdAsync(ScopeLevelKeys.Tenant), tenantId);

    private async Task<ScopeRef> WorkspaceAsync() => new(await _fixture.LevelIdAsync(WorkspaceScopeHierarchy.Key), _fixture.Workspace);

    private async Task<Guid> AddUserAsync()
    {
        await using var auth = _fixture.CreateAuthContext();
        var user = new User { Email = $"{Guid.NewGuid():N}@example.com", DisplayName = "Someone", IsActive = true };
        auth.Users.Add(user);
        await auth.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>The built-in Admin of a level, created as <c>LevelAdminSeeder</c> would when missing.</summary>
    private async Task<Guid> BuiltInAdminAsync(string levelKey)
    {
        var systemLevelId = await _fixture.LevelIdAsync(ScopeLevelKeys.System);
        var levelId = await _fixture.LevelIdAsync(levelKey);
        await using var auth = _fixture.CreateAuthContext();
        var existing = await auth.Roles.Where(r => r.IsBuiltIn && r.AssignableLevelId == levelId).Select(r => (Guid?)r.Id).FirstOrDefaultAsync();
        if (existing is not null)
        {
            return existing.Value;
        }

        var role = new Role
        {
            Name = GroundUp.Auth.Core.AuthRoleNames.AdminOf(levelKey == ScopeLevelKeys.System ? "System" : "Tenant"),
            RoleType = levelKey == ScopeLevelKeys.System ? RoleType.System : RoleType.Application,
            OwnerLevelId = systemLevelId,
            OwnerScopeId = ScopeIds.System,
            AssignableLevelId = levelId,
            IsBuiltIn = true
        };
        auth.Roles.Add(role);
        await auth.SaveChangesAsync();
        return role.Id;
    }

    /// <summary>A role owned at a tenant, assignable at <paramref name="assignableLevelKey"/>, with one policy key.</summary>
    private async Task<Guid> RoleWithPolicyAsync(Guid ownerTenantId, string assignableLevelKey, string key, PermissionEffect effect)
    {
        var tenantLevelId = await _fixture.LevelIdAsync(ScopeLevelKeys.Tenant);
        await using var auth = _fixture.CreateAuthContext();
        var role = new Role
        {
            Name = $"Role {Guid.NewGuid():N}",
            RoleType = RoleType.Application,
            OwnerLevelId = tenantLevelId,
            OwnerScopeId = ownerTenantId,
            AssignableLevelId = await _fixture.LevelIdAsync(assignableLevelKey)
        };
        var policy = new Policy { Name = $"Policy {Guid.NewGuid():N}", OwnerLevelId = tenantLevelId, OwnerScopeId = ownerTenantId };
        var permission = new Permission { Key = key, Name = key, Module = "gu105" };
        auth.AddRange(role, policy, permission);
        await auth.SaveChangesAsync();
        auth.AddRange(
            new RolePolicy { RoleId = role.Id, PolicyId = policy.Id },
            new PolicyPermission { PolicyId = policy.Id, PermissionId = permission.Id, Effect = effect });
        await auth.SaveChangesAsync();
        return role.Id;
    }

    /// <summary>An Active membership at the scope (reused when present) and the assignment there.</summary>
    private async Task AssignAsync(Guid userId, Guid roleId, ScopeRef scope)
    {
        await using var auth = _fixture.CreateAuthContext();
        if (!await auth.Memberships.AnyAsync(m => m.UserId == userId && m.ScopeId == scope.ScopeId))
        {
            auth.Memberships.Add(new Membership { UserId = userId, LevelId = scope.LevelId, ScopeId = scope.ScopeId, Status = MembershipStatus.Active });
        }

        auth.UserRoles.Add(new UserRole { UserId = userId, RoleId = roleId, LevelId = scope.LevelId, ScopeId = scope.ScopeId, Source = RoleAssignmentSource.Manual });
        await auth.SaveChangesAsync();
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid TenantId => Guid.Empty;
    }
}
