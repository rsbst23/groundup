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
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using GroundUp.Services.Scopes;
using GroundUp.Tests.Integration.Auth;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GroundUp.Tests.Integration.Scopes;

/// <summary>
/// GU-105 D3 against real Postgres, at the service level (agreed with Rob in task 10): every level
/// below System is optional. Three setups: no Tenant level (System and an app's own level), tenants
/// only, and several levels (tenants with workspaces, also covered by <see cref="ScopedPermissionCheckTests"/>).
/// In each, chains resolve, roles granted at a scope count there and only there, and an inheriting
/// level counts the roles above it.
/// </summary>
[Collection("AuthPostgres")]
public sealed class LevelSetupsTests : AuthIntegrationTestBase
{
    // An app's own level directly under System, with no Tenant level registered
    private static readonly ScopeLevelDto System = new(Guid.NewGuid(), ScopeLevelKeys.System, "System", null, null, false, false, 0);
    private static readonly ScopeLevelDto Region = new(Guid.NewGuid(), "region", "Region", null, System.Id, false, false, 1);
    private static readonly ScopeLevelDto Tenant = TestLevels.Tenant;
    private static readonly ScopeLevelDto Workspace = new(Guid.NewGuid(), "workspace", "Workspace", null, TestLevels.TenantId, false, false, 2);

    public LevelSetupsTests(AuthPostgresFixture fixture) : base(fixture) { }

    [Fact]
    public async Task NoTenantLevel_AnAppLevelUnderSystem_GrantsCountAtTheirScopeOnly()
    {
        var registry = new Registry([System, Region]);
        var regions = new FakeHierarchy("region", System.Key, ScopeIds.System);
        var (north, south) = (regions.Add("North"), regions.Add("South"));
        var key = $"gu105.d3.{Guid.NewGuid():N}";
        var user = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"d3-{Guid.NewGuid():N}@test.com");
        var role = await RoleWithKeyAsync(System.Id, ScopeIds.System, Region.Id, key);
        await AssignAsync(user, role, new ScopeRef(Region.Id, north));
        await using var context = Fixture.CreateContext();
        var (permissions, chains) = await CreateAsync(context, registry, regions);

        (await chains.GetChainAsync(new ScopeRef(Region.Id, north)))!.Nodes.Select(n => n.LevelKey).Should().Equal("region", "system");
        (await permissions.HasPermissionAtScopeAsync(user, key, new ScopeRef(Region.Id, north))).Should().BeTrue();
        (await permissions.HasPermissionAtScopeAsync(user, key, new ScopeRef(Region.Id, south))).Should().BeFalse();
        (await permissions.HasPermissionAtScopeAsync(user, key, new ScopeRef(System.Id, ScopeIds.System))).Should().BeFalse();
    }

    [Fact]
    public async Task TenantsOnly_ARoleInTheParentTenant_CountsInTheChild()
    {
        var registry = new Registry([TestLevels.System, Tenant]);
        var parentId = await SeedTenantAsync("D3 Parent", $"d3p-{Guid.NewGuid():N}");
        var childId = await SeedTenantAsync("D3 Child", $"d3c-{Guid.NewGuid():N}", parentId);
        var key = $"gu105.d3.{Guid.NewGuid():N}";
        var user = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"d3-{Guid.NewGuid():N}@test.com");
        var role = await RoleWithKeyAsync(Tenant.Id, parentId, Tenant.Id, key);
        await AssignAsync(user, role, new ScopeRef(Tenant.Id, parentId));
        await using var context = Fixture.CreateContext();
        var (permissions, _) = await CreateAsync(context, registry);

        (await permissions.HasPermissionAtScopeAsync(user, key, new ScopeRef(Tenant.Id, childId))).Should().BeTrue("Tenant inherits roles");
        (await permissions.HasPermissionAtScopeAsync(user, key, new ScopeRef(TestLevels.SystemId, ScopeIds.System))).Should().BeFalse();
    }

    [Fact]
    public async Task SeveralLevels_ATenantRole_DoesNotCountInAWorkspace_AWorkspaceGrantDoes()
    {
        var registry = new Registry([TestLevels.System, Tenant, Workspace]);
        var tenantId = await SeedTenantAsync("D3 Org", $"d3o-{Guid.NewGuid():N}");
        var workspaces = new FakeHierarchy("workspace", Tenant.Key, tenantId);
        var caseId = workspaces.Add("Case 1");
        var key = $"gu105.d3.{Guid.NewGuid():N}";
        var user = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"d3-{Guid.NewGuid():N}@test.com");
        var tenantRole = await RoleWithKeyAsync(Tenant.Id, tenantId, Tenant.Id, key);
        await AssignAsync(user, tenantRole, new ScopeRef(Tenant.Id, tenantId));
        await using var context = Fixture.CreateContext();
        var (permissions, _) = await CreateAsync(context, registry, workspaces);
        var workspace = new ScopeRef(Workspace.Id, caseId);

        (await permissions.HasPermissionAtScopeAsync(user, key, workspace)).Should().BeFalse("Workspace does not inherit roles");

        var workspaceRole = await RoleWithKeyAsync(Tenant.Id, tenantId, Workspace.Id, key);
        await AssignAsync(user, workspaceRole, workspace);
        await using var fresh = Fixture.CreateContext();
        var (again, _) = await CreateAsync(fresh, registry, workspaces);
        (await again.HasPermissionAtScopeAsync(user, key, workspace)).Should().BeTrue();
    }

    // ── Helpers ───────────────────────────────────────────────────

    private async Task<(PermissionService Permissions, ScopeChainService Chains)> CreateAsync(
        AuthDbContext context, IScopeLevelRegistry registry, params IScopeHierarchy[] appHierarchies)
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        IScopeHierarchy[] hierarchies = await registry.GetAsync(ScopeLevelKeys.Tenant) is null
            ? [new SystemScopeHierarchy(), .. appHierarchies]
            : [new SystemScopeHierarchy(), new TenantScopeHierarchy(context), .. appHierarchies];
        var chains = new ScopeChainService(registry, hierarchies, cache, NullLogger<ScopeChainService>.Instance);
        var userRoles = new UserRoleRepository(context, CreateTenantContext(Guid.Empty), new AuthScopeLevels(registry));
        var permissions = new PermissionService(
            userRoles, chains, registry, new FixedCurrentScope(null), cache,
            Options.Create(new AuthOptions { PermissionCacheTtlMinutes = 15 }));
        return (permissions, chains);
    }

    private async Task<Guid> RoleWithKeyAsync(Guid ownerLevelId, Guid ownerScopeId, Guid assignableLevelId, string key)
    {
        var role = new Role
        {
            Name = $"Role {Guid.NewGuid():N}", RoleType = RoleType.Application,
            OwnerLevelId = ownerLevelId, OwnerScopeId = ownerScopeId, AssignableLevelId = assignableLevelId
        };
        var policy = new Policy { Name = $"Policy {Guid.NewGuid():N}", OwnerLevelId = ownerLevelId, OwnerScopeId = ownerScopeId };
        var permissionId = await SeedPermissionAsync(key, key, "gu105");
        DbContext.AddRange(role, policy);
        await DbContext.SaveChangesAsync();
        DbContext.AddRange(
            new RolePolicy { RoleId = role.Id, PolicyId = policy.Id },
            new PolicyPermission { PolicyId = policy.Id, PermissionId = permissionId, Effect = PermissionEffect.Allow });
        await DbContext.SaveChangesAsync();
        return role.Id;
    }

    /// <summary>An Active membership at the scope and the assignment there.</summary>
    private async Task AssignAsync(Guid userId, Guid roleId, ScopeRef scope)
    {
        DbContext.Memberships.Add(new Membership { UserId = userId, LevelId = scope.LevelId, ScopeId = scope.ScopeId, Status = MembershipStatus.Active });
        DbContext.UserRoles.Add(new UserRole { UserId = userId, RoleId = roleId, LevelId = scope.LevelId, ScopeId = scope.ScopeId, Source = RoleAssignmentSource.Manual });
        await DbContext.SaveChangesAsync();
    }

    private sealed class Registry(IReadOnlyList<ScopeLevelDto> levels) : IScopeLevelRegistry
    {
        public Task<IReadOnlyList<ScopeLevelDto>> GetAllAsync(CancellationToken cancellationToken = default) => Task.FromResult(levels);

        public Task<ScopeLevelDto?> GetAsync(string key, CancellationToken cancellationToken = default)
            => Task.FromResult(levels.FirstOrDefault(l => l.Key == key));

        public Task<ScopeLevelDto?> GetAsync(Guid levelId, CancellationToken cancellationToken = default)
            => Task.FromResult(levels.FirstOrDefault(l => l.Id == levelId));

        public void Invalidate()
        {
        }
    }

    /// <summary>An app's own level, in memory: every scope sits directly under one parent.</summary>
    private sealed class FakeHierarchy(string levelKey, string parentLevelKey, Guid parentScopeId) : IScopeHierarchy
    {
        private readonly Dictionary<Guid, string> _names = [];

        public string LevelKey => levelKey;

        public Guid Add(string name)
        {
            var id = Guid.NewGuid();
            _names[id] = name;
            return id;
        }

        public Task<IReadOnlyList<ScopeNodeInfo>> GetAncestorsAsync(Guid scopeId, CancellationToken cancellationToken = default)
            => GetNodesAsync([scopeId], cancellationToken);

        public Task<IReadOnlyList<ScopeNodeInfo>> GetNodesAsync(IReadOnlyCollection<Guid> scopeIds, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ScopeNodeInfo>>(scopeIds
                .Where(_names.ContainsKey)
                .Select(id => new ScopeNodeInfo(id, _names[id], parentLevelKey, parentScopeId))
                .ToList());

        public Task<PaginatedData<ScopeNodeInfo>> GetChildrenAsync(
            string parentLevel, Guid parentScope, FilterParams filter, CancellationToken cancellationToken = default)
            => Task.FromResult(ScopeNodePages.From(
                parentLevel == parentLevelKey && parentScope == parentScopeId
                    ? _names.Select(n => new ScopeNodeInfo(n.Key, n.Value, parentLevelKey, parentScopeId)).ToList()
                    : [],
                _names.Count,
                filter));

        public Task<IReadOnlyList<ScopeNodeInfo>> SearchAsync(string term, int limit, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ScopeNodeInfo>>(_names
                .Where(n => n.Value.Contains(term, StringComparison.OrdinalIgnoreCase))
                .OrderBy(n => n.Value, StringComparer.OrdinalIgnoreCase)
                .Take(limit)
                .Select(n => new ScopeNodeInfo(n.Key, n.Value, parentLevelKey, parentScopeId))
                .ToList());
    }
}
