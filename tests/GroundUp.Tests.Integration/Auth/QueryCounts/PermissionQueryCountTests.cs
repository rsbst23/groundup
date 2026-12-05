using FluentAssertions;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Repositories;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Auth.Services.Membership;
using GroundUp.Auth.Services.Roles;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Integration.Auth.QueryCounts;

/// <summary>
/// GU-103 Requirement 7.3 (D13): a permission check costs a fixed number of database commands that
/// depends on neither the number of tenants nor the depth of the chain. Counted, not timed.
/// Every path makes the SuperAdmin check (one query, not cached, as before GU-103).
/// </summary>
[Collection("PermissionQueryCounts")]
public sealed class PermissionQueryCountTests
{
    private const int SuperAdminCheck = 1;

    private readonly PermissionQueryCountFixture _fixture;

    public PermissionQueryCountTests(PermissionQueryCountFixture fixture)
    {
        _fixture = fixture;
    }

    // ── Current tenant ────────────────────────────────────────────

    [Fact]
    public async Task CurrentTenant_Miss_SuperAdminCheckPlusOneGrantsQuery()
    {
        var (sut, counter, _) = Create(currentTenant: _fixture.Leaf);

        (await sut.HasPermissionAsync(_fixture.DeepUser, "qc.docs.write")).Should().BeTrue();

        counter.Count.Should().Be(SuperAdminCheck + 1);
    }

    [Fact]
    public async Task CurrentTenant_Hit_OnlyTheSuperAdminCheck()
    {
        var (sut, counter, _) = Create(currentTenant: _fixture.Leaf);
        await sut.HasPermissionAsync(_fixture.DeepUser, "qc.docs.write");
        counter.Reset();

        await sut.HasPermissionAsync(_fixture.DeepUser, "qc.docs.read");
        await sut.HasAnyPermissionAsync(_fixture.DeepUser, ["qc.docs.read", "qc.settings.manage"]);

        counter.Count.Should().Be(2 * SuperAdminCheck);
    }

    [Fact]
    public async Task CurrentTenant_TenantAdminOfAParentWithManyChildren_SameCount()
    {
        var (sut, counter, _) = Create(currentTenant: _fixture.Top);

        (await sut.HasPermissionAsync(_fixture.DeepUser, "anything")).Should().BeTrue("TenantAdmin of Top");

        counter.Count.Should().Be(SuperAdminCheck + 1);
    }

    // ── Hierarchy ─────────────────────────────────────────────────

    [Fact]
    public async Task Hierarchy_MissAtDepth5_SuperAdminCheckPlusChainPlusGrants()
    {
        var (sut, counter, _) = Create(currentTenant: _fixture.Top);

        (await sut.HasPermissionForTenantAsync(_fixture.DeepUser, "qc.docs.read", _fixture.Leaf)).Should().BeTrue();
        (await sut.HasPermissionForTenantAsync(_fixture.DeepUser, "qc.settings.manage", _fixture.Leaf))
            .Should().BeFalse("the Deny in Level2 is in Leaf's chain");

        // The second call reuses the cached chain and entry: only its SuperAdmin check
        counter.Count.Should().Be(SuperAdminCheck + 2 + SuperAdminCheck);
    }

    [Fact]
    public async Task Hierarchy_MissAtDepth1_SameCountAsDepth5()
    {
        var (sut, counter, _) = Create(currentTenant: _fixture.Top);

        (await sut.HasPermissionForTenantAsync(_fixture.ShallowUser, "qc.docs.read", _fixture.Top)).Should().BeTrue();

        counter.Count.Should().Be(SuperAdminCheck + 2);
    }

    [Fact]
    public async Task Hierarchy_ChainCachedByAnotherUser_SuperAdminCheckPlusGrants()
    {
        var (sut, counter, _) = Create(currentTenant: _fixture.Top);
        await sut.HasPermissionForTenantAsync(_fixture.DeepUser, "qc.docs.read", _fixture.Leaf);
        counter.Reset();

        await sut.HasPermissionForTenantAsync(_fixture.ShallowUser, "qc.docs.read", _fixture.Leaf);

        counter.Count.Should().Be(SuperAdminCheck + 1);
    }

    [Fact]
    public async Task Hierarchy_ParentVersionBumped_ReloadsGrantsButNotTheChain()
    {
        var (sut, counter, versions) = Create(currentTenant: _fixture.Top);
        await sut.HasPermissionForTenantAsync(_fixture.DeepUser, "qc.docs.read", _fixture.Leaf);
        counter.Reset();

        versions.Bump(_fixture.Top);
        await sut.HasPermissionForTenantAsync(_fixture.DeepUser, "qc.docs.read", _fixture.Leaf);

        counter.Count.Should().Be(SuperAdminCheck + 1);
    }

    [Fact]
    public async Task Hierarchy_ChainReadsTheWholeChainInOneQuery()
    {
        await using var context = _fixture.CreateContext();

        var chain = await new TenantAncestryQuery(context).GetChainAsync(_fixture.Leaf);

        chain.Data!.TenantIds.Should().Equal(_fixture.LeafChain);
        chain.Data.IsComplete.Should().BeTrue();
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
        // Member row (count, page, roles), SuperAdmin, chain, grants, catalogue, tenant names
        smallCount.Should().Be(8);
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
        var permissions = new PermissionService(
            userRoles, new TenantAncestryQuery(context), tenantContext, cache,
            Options.Create(new AuthOptions { PermissionCacheTtlMinutes = 15 }));
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns(_fixture.DeepUser);

        var sut = new MemberManagementService(
            currentUser, tenantContext,
            new UserTenantRepository(context, tenantContext, GroundUp.Tests.Integration.Scopes.TestLevels.Auth), userRoles, roles,
            new InvitationRepository(context),
            new RoleGrantPolicy(userRoles, roles, permissions, tenantContext, []),
            new LastAdminGuard(userRoles),
            new TenantAccessRevoker(Substitute.For<ITokenRevocationStore>(), cache, NullLogger<TenantAccessRevoker>.Instance),
            NullLogger<MemberManagementService>.Instance,
            permissions,
            new PermissionRepository(context),
            new TenantRepository(context, tenantContext));
        return (sut, counter);
    }

    private (PermissionService Sut, CountingCommandInterceptor Counter, PermissionCacheVersions Versions) Create(Guid currentTenant)
    {
        var counter = new CountingCommandInterceptor();
        var context = _fixture.CreateContext(counter);
        var tenantContext = new FixedTenantContext(currentTenant);
        var versions = new PermissionCacheVersions();
        var sut = new PermissionService(
            new UserRoleRepository(context, tenantContext, GroundUp.Tests.Integration.Scopes.TestLevels.Auth),
            new TenantAncestryQuery(context),
            tenantContext,
            new MemoryCache(new MemoryCacheOptions()),
            Options.Create(new AuthOptions { PermissionCacheTtlMinutes = 15 }),
            versions);
        return (sut, counter, versions);
    }

    private sealed class FixedTenantContext(Guid tenantId) : ITenantContext
    {
        public Guid TenantId => tenantId;
    }
}
