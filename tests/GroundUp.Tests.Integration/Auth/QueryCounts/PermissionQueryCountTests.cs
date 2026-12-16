using FluentAssertions;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Repositories;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Membership;
using GroundUp.Auth.Services.Roles;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GroundUp.Tests.Integration.Auth.QueryCounts;

/// <summary>
/// GU-103 Requirement 7.3 (D13) and GU-105 design §9: a permission check costs a fixed number of
/// database commands that depends on neither the number of tenants nor the depth of the chain.
/// Counted, not timed. Cold: the System Admin check, the chain (one query for a tenant and all its
/// parents) and the grants. Warm: the System Admin check only (one query, not cached, as before).
/// </summary>
[Collection("PermissionQueryCounts")]
public sealed class PermissionQueryCountTests
{
    private const int SystemAdminCheck = 1;
    private const int Cold = SystemAdminCheck + 2;

    private readonly PermissionQueryCountFixture _fixture;

    public PermissionQueryCountTests(PermissionQueryCountFixture fixture)
    {
        _fixture = fixture;
    }

    // ── Current scope ─────────────────────────────────────────────

    [Fact]
    public async Task CurrentTenant_Miss_SystemAdminCheckPlusChainPlusGrants()
    {
        var (sut, counter, _) = Create(currentTenant: _fixture.Leaf);

        (await sut.HasPermissionAsync(_fixture.DeepUser, "qc.docs.write")).Should().BeTrue();

        counter.Count.Should().Be(Cold);
    }

    [Fact]
    public async Task CurrentTenant_Hit_OnlyTheSystemAdminCheck()
    {
        var (sut, counter, _) = Create(currentTenant: _fixture.Leaf);
        await sut.HasPermissionAsync(_fixture.DeepUser, "qc.docs.write");
        counter.Reset();

        await sut.HasPermissionAsync(_fixture.DeepUser, "qc.docs.read");
        await sut.HasAnyPermissionAsync(_fixture.DeepUser, ["qc.docs.read", "qc.settings.manage"]);

        counter.Count.Should().Be(2 * SystemAdminCheck);
    }

    [Fact]
    public async Task CurrentTenant_TenantAdminOfAParentWithManyChildren_SameCount()
    {
        var (sut, counter, _) = Create(currentTenant: _fixture.Top);

        (await sut.HasPermissionAsync(_fixture.DeepUser, "anything")).Should().BeTrue("TenantAdmin of Top");

        counter.Count.Should().Be(Cold);
    }

    // ── At a given scope ──────────────────────────────────────────

    [Fact]
    public async Task AtScope_MissAtDepth5_SystemAdminCheckPlusChainPlusGrants()
    {
        var (sut, counter, _) = Create(currentTenant: _fixture.Top);

        (await sut.HasPermissionAtScopeAsync(_fixture.DeepUser, "qc.docs.read", Tenant(_fixture.Leaf))).Should().BeTrue();
        (await sut.HasPermissionAtScopeAsync(_fixture.DeepUser, "qc.settings.manage", Tenant(_fixture.Leaf)))
            .Should().BeFalse("the Deny in Level2 is in Leaf's chain");

        // The second call reuses the cached chain and entry: only its System Admin check
        counter.Count.Should().Be(Cold + SystemAdminCheck);
    }

    [Fact]
    public async Task AtScope_MissAtDepth1_SameCountAsDepth5()
    {
        var (sut, counter, _) = Create(currentTenant: _fixture.Top);

        (await sut.HasPermissionAtScopeAsync(_fixture.ShallowUser, "qc.docs.read", Tenant(_fixture.Top))).Should().BeTrue();

        counter.Count.Should().Be(Cold);
    }

    [Fact]
    public async Task AtScope_ChainCachedByAnotherUser_SystemAdminCheckPlusGrants()
    {
        var (sut, counter, _) = Create(currentTenant: _fixture.Top);
        await sut.HasPermissionAtScopeAsync(_fixture.DeepUser, "qc.docs.read", Tenant(_fixture.Leaf));
        counter.Reset();

        await sut.HasPermissionAtScopeAsync(_fixture.ShallowUser, "qc.docs.read", Tenant(_fixture.Leaf));

        counter.Count.Should().Be(SystemAdminCheck + 1);
    }

    [Fact]
    public async Task AtScope_ParentVersionBumped_ReloadsGrantsButNotTheChain()
    {
        var (sut, counter, versions) = Create(currentTenant: _fixture.Top);
        await sut.HasPermissionAtScopeAsync(_fixture.DeepUser, "qc.docs.read", Tenant(_fixture.Leaf));
        counter.Reset();

        versions.Bump(_fixture.Top);
        await sut.HasPermissionAtScopeAsync(_fixture.DeepUser, "qc.docs.read", Tenant(_fixture.Leaf));

        counter.Count.Should().Be(SystemAdminCheck + 1);
    }

    [Fact]
    public async Task Chain_ReadsTheWholeTenantChainInOneQuery()
    {
        var counter = new CountingCommandInterceptor();
        await using var context = _fixture.CreateContext(counter);

        var chain = await TestPermissionServices.Chains(context, new MemoryCache(new MemoryCacheOptions())).GetChainAsync(Tenant(_fixture.Leaf));

        chain!.Nodes.Select(n => n.Scope.ScopeId).Should().Equal([.. _fixture.LeafChain, ScopeIds.System]);
        counter.Count.Should().Be(1);
    }

    // ── Implicit roles (GU-116) ───────────────────────────────────

    [Fact]
    public async Task AtScope_HeldThroughTheParentsImplicitRole_SameColdAndWarmCounts()
    {
        // A new organization under Leaf whose implicit role is held by Leaf's members: the grants query
        // carries the implicit part, so a check costs what it costs without one
        var (userId, scopeId, key) = await SeedImplicitRoleUnderLeafAsync();
        var (sut, counter, _) = Create(currentTenant: _fixture.Top);

        (await sut.HasPermissionAtScopeAsync(userId, key, Tenant(scopeId))).Should().BeTrue();
        counter.Count.Should().Be(Cold);

        counter.Reset();
        (await sut.HasPermissionAtScopeAsync(userId, key, Tenant(scopeId))).Should().BeTrue();
        counter.Count.Should().Be(SystemAdminCheck);
    }

    // ── Explanation ───────────────────────────────────────────────

    [Fact]
    public async Task Explanation_SameCountFor20And500CatalogueKeys()
    {
        await EnsureCatalogueSizeAsync(20);
        var (sut, counter) = CreateMemberService(currentTenant: _fixture.Leaf);
        var small = await sut.GetEffectivePermissionsAsync(_fixture.DeepUser, new FilterParams { PageSize = 10 });
        var smallCount = counter.Count;

        await EnsureCatalogueSizeAsync(500);
        (sut, counter) = CreateMemberService(currentTenant: _fixture.Leaf);
        var large = await sut.GetEffectivePermissionsAsync(_fixture.DeepUser, new FilterParams { PageSize = 10 });

        small.Success.Should().BeTrue(small.Message);
        large.Data!.TotalRecords.Should().BeGreaterThanOrEqualTo(500);
        counter.Count.Should().Be(smallCount);
        // Member row (count, page, roles), System Admin, chain (with the names), grants, catalogue
        smallCount.Should().Be(7);
    }

    private static ScopeRef Tenant(Guid tenantId) => TestPermissionServices.Scope(tenantId);

    /// <summary>
    /// A new organization under Leaf with an implicit role (a policy allowing a new key) and a user who
    /// is a member of Leaf only.
    /// </summary>
    private async Task<(Guid UserId, Guid ScopeId, string Key)> SeedImplicitRoleUnderLeafAsync()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var key = $"qc.implicit.{suffix[..8]}";
        await using var context = _fixture.CreateContext();
        var child = new GroundUp.Auth.Core.Entities.Tenant
        {
            Name = $"Implicit {suffix}",
            Slug = $"implicit-{suffix}",
            ParentTenantId = _fixture.Leaf,
            OnboardingMode = GroundUp.Auth.Core.Enums.OnboardingMode.InviteOnly,
            IsActive = true
        };
        var user = new GroundUp.Auth.Core.Entities.User { Email = $"implicit-{suffix}@example.com", DisplayName = "Implicit", IsActive = true };
        var role = GroundUp.Tests.Integration.Scopes.TestLevels.Role(_fixture.Leaf, $"Implicit {suffix}");
        var policy = GroundUp.Tests.Integration.Scopes.TestLevels.Policy(_fixture.Leaf, $"Implicit {suffix}");
        var permission = new GroundUp.Auth.Core.Entities.Permission { Key = key, Name = key, Module = "qc" };
        context.AddRange(child, user, role, policy, permission);
        context.Add(new GroundUp.Auth.Core.Entities.PolicyPermission { Policy = policy, Permission = permission });
        context.Add(new GroundUp.Auth.Core.Entities.RolePolicy { Role = role, Policy = policy });
        context.Add(GroundUp.Tests.Integration.Scopes.TestLevels.Membership(user.Id, _fixture.Leaf));
        await context.SaveChangesAsync();
        context.Add(new GroundUp.Auth.Core.Entities.ScopeImplicitRole
        {
            LevelId = GroundUp.Tests.Integration.Scopes.TestLevels.TenantId,
            ScopeId = child.Id,
            ParentLevelId = GroundUp.Tests.Integration.Scopes.TestLevels.TenantId,
            ParentScopeId = _fixture.Leaf,
            RoleId = role.Id
        });
        await context.SaveChangesAsync();
        return (user.Id, child.Id, key);
    }

    private async Task EnsureCatalogueSizeAsync(int size)
    {
        await using var context = _fixture.CreateContext();
        var existing = await context.Permissions.CountAsync();
        context.Permissions.AddRange(Enumerable.Range(existing, Math.Max(0, size - existing))
            .Select(i => new GroundUp.Auth.Core.Entities.Permission { Key = $"qc.bulk.{i:D4}", Name = $"Bulk {i}", Module = "qcbulk" }));
        await context.SaveChangesAsync();
    }

    private (MemberManagementService Sut, CountingCommandInterceptor Counter) CreateMemberService(Guid currentTenant)
    {
        var counter = new CountingCommandInterceptor();
        var context = _fixture.CreateContext(counter);
        var tenantContext = new FixedTenantContext(currentTenant);
        var userRoles = new UserRoleRepository(context, tenantContext, GroundUp.Tests.Integration.Scopes.TestLevels.Auth);
        var roles = new RoleRepository(context, tenantContext, GroundUp.Tests.Integration.Scopes.TestLevels.Auth);
        var cache = new MemoryCache(new MemoryCacheOptions());
        var permissions = TestPermissionServices.Create(context, userRoles, currentTenant, cache);
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns(_fixture.DeepUser);

        var chains = TestPermissionServices.Chains(context, cache);
        var revoker = new ScopeAccessRevoker(Substitute.For<ITokenRevocationStore>(), cache, NullLogger<ScopeAccessRevoker>.Instance);
        var memberships = Substitute.For<GroundUp.Auth.Data.Abstractions.IMembershipRepository>();
        var unitOfWork = Substitute.For<GroundUp.Data.Abstractions.IUnitOfWork>();
        var sut = new MemberManagementService(
            currentUser,
            new GroundUp.Services.Scopes.FixedCurrentScope(new GroundUp.Core.Scopes.ScopeRef(GroundUp.Tests.Integration.Scopes.TestLevels.TenantId, currentTenant)),
            chains,
            GroundUp.Tests.Integration.Scopes.TestLevels.Registry,
            new UserTenantRepository(context, tenantContext, GroundUp.Tests.Integration.Scopes.TestLevels.Auth),
            memberships, userRoles, roles, Substitute.For<GroundUp.Auth.Data.Abstractions.IUserRepository>(),
            new InvitationRepository(context),
            new RoleGrantPolicy(userRoles, roles, permissions, chains, GroundUp.Tests.Integration.Scopes.TestLevels.Registry, []),
            new LastAdminGuard(userRoles),
            new MembershipCascade(memberships, userRoles, unitOfWork, revoker, chains, GroundUp.Tests.Integration.Scopes.TestLevels.Registry),
            revoker, unitOfWork, permissions,
            NullLogger<MemberManagementService>.Instance,
            new PermissionRepository(context, new GroundUp.Auth.Core.Permissions.PermissionCatalog(
                [new GroundUp.Auth.Core.Permissions.AuthPermissionDefinitions(), new GroundUp.Auth.Core.Permissions.SettingsPermissionDefinitions()])));
        return (sut, counter);
    }

    private (PermissionService Sut, CountingCommandInterceptor Counter, PermissionCacheVersions Versions) Create(Guid currentTenant)
    {
        var counter = new CountingCommandInterceptor();
        var context = _fixture.CreateContext(counter);
        var tenantContext = new FixedTenantContext(currentTenant);
        var versions = new PermissionCacheVersions();
        var sut = TestPermissionServices.Create(
            context,
            new UserRoleRepository(context, tenantContext, GroundUp.Tests.Integration.Scopes.TestLevels.Auth),
            currentTenant,
            versions: versions);
        return (sut, counter, versions);
    }

    private sealed class FixedTenantContext(Guid tenantId) : ITenantContext
    {
        public Guid TenantId => tenantId;
    }
}
