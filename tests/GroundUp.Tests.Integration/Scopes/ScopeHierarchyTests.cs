using FluentAssertions;
using GroundUp.Auth.Data.Postgres.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using ProjectTracker.Api.Scopes;
using GroundUp.Services.Scopes;
using GroundUp.Tests.Integration.Auth.QueryCounts;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace GroundUp.Tests.Integration.Scopes;

/// <summary>
/// The Tenant and sample Workspace hierarchies on Postgres, and the chain through them, with query
/// counts (GU-105 Requirement 2, design §3, §9). Counted, not timed.
/// </summary>
[Collection("ScopeHierarchy")]
public sealed class ScopeHierarchyTests
{
    private readonly ScopeHierarchyFixture _fixture;

    public ScopeHierarchyTests(ScopeHierarchyFixture fixture)
    {
        _fixture = fixture;
    }

    // ── Tenant hierarchy ──────────────────────────────────────────

    [Fact]
    public async Task Tenant_GetAncestorsAsync_ReturnsTheTenantAndItsParentsWithNamesInOneQuery()
    {
        var counter = new CountingCommandInterceptor();
        await using var context = _fixture.CreateAuthContext(counter);

        var ancestors = await new TenantScopeHierarchy(context).GetAncestorsAsync(_fixture.Leaf);

        ancestors.Select(a => a.ScopeId).Should().Equal(_fixture.LeafChain);
        ancestors.Select(a => a.Name).Should().Equal("Leaf", "Level3", "Level2", "Level1", "Top");
        ancestors[0].ParentLevelKey.Should().Be(ScopeLevelKeys.Tenant);
        ancestors[^1].ParentLevelKey.Should().Be(ScopeLevelKeys.System);
        ancestors[^1].ParentScopeId.Should().Be(ScopeIds.System);
        counter.Count.Should().Be(1);
    }

    [Fact]
    public async Task Tenant_GetAncestorsAsync_DeletedTenantIsNotAScope_ButStaysInItsChildrensChain()
    {
        await using var context = _fixture.CreateAuthContext();
        var sut = new TenantScopeHierarchy(context);

        (await sut.GetAncestorsAsync(_fixture.Gone)).Should().BeEmpty();
        (await sut.GetAncestorsAsync(_fixture.UnderGone)).Select(a => a.Name).Should().Equal("UnderGone", "Gone", "Top");
    }

    [Fact]
    public async Task Tenant_UnknownOrSystemId_IsNotAScope()
    {
        await using var context = _fixture.CreateAuthContext();
        var sut = new TenantScopeHierarchy(context);

        (await sut.GetAncestorsAsync(Guid.NewGuid())).Should().BeEmpty();
        (await sut.GetAncestorsAsync(ScopeIds.System)).Should().BeEmpty();
        (await sut.GetNodesAsync([ScopeIds.System, Guid.NewGuid()])).Should().BeEmpty();
    }

    [Fact]
    public async Task Tenant_GetNodesAsync_ReturnsExistingTenantsWithParents()
    {
        await using var context = _fixture.CreateAuthContext();

        var nodes = await new TenantScopeHierarchy(context).GetNodesAsync([_fixture.Top, _fixture.Leaf, _fixture.Gone]);

        nodes.Select(n => n.Name).Should().BeEquivalentTo(["Top", "Leaf"]);
        nodes.Single(n => n.Name == "Top").ParentLevelKey.Should().Be(ScopeLevelKeys.System);
        nodes.Single(n => n.Name == "Leaf").ParentLevelKey.Should().Be(ScopeLevelKeys.Tenant);
    }

    [Fact]
    public async Task Tenant_ChildrenOfSystem_AreTheTopLevelTenants()
    {
        await using var context = _fixture.CreateAuthContext();

        var page = await new TenantScopeHierarchy(context).GetChildrenAsync(
            ScopeLevelKeys.System, ScopeIds.System, new FilterParams { SearchTerm = "Top" });

        page.Items.Should().ContainSingle(i => i.ScopeId == _fixture.Top);
    }

    [Fact]
    public async Task Tenant_ChildrenOfATenant_ArePagedByNameAndSearchable()
    {
        await using var context = _fixture.CreateAuthContext();
        var sut = new TenantScopeHierarchy(context);

        // Level1, the siblings; Gone is deleted
        var page = await sut.GetChildrenAsync(ScopeLevelKeys.Tenant, _fixture.Top, new FilterParams { PageNumber = 2, PageSize = 50 });
        page.TotalRecords.Should().Be(ScopeHierarchyFixture.SiblingCount + 1);
        page.Items.Should().HaveCount(50);
        page.Items.Select(i => i.Name).Should().BeInAscendingOrder(StringComparer.Ordinal);

        var search = await sut.GetChildrenAsync(ScopeLevelKeys.Tenant, _fixture.Top, new FilterParams { SearchTerm = "sibling012" });
        search.Items.Select(i => i.Name).Should().Equal(Enumerable.Range(120, 10).Select(i => $"Sibling{i:D4}"));

        var literal = await sut.GetChildrenAsync(ScopeLevelKeys.Tenant, _fixture.Top, new FilterParams { SearchTerm = "%" });
        literal.TotalRecords.Should().Be(0, "a % in the search is matched literally");
    }

    [Fact]
    public async Task Tenant_ChildrenOfAnotherLevel_AreEmpty()
    {
        await using var context = _fixture.CreateAuthContext();

        var page = await new TenantScopeHierarchy(context).GetChildrenAsync(WorkspaceScopeHierarchy.Key, _fixture.Workspace, new FilterParams());

        page.Items.Should().BeEmpty();
    }

    // ── Workspace hierarchy (sample) ──────────────────────────────

    [Fact]
    public async Task Workspace_ParentIsItsTenant()
    {
        await using var context = _fixture.CreateSampleContext();

        var node = (await new WorkspaceScopeHierarchy(context).GetAncestorsAsync(_fixture.Workspace)).Should().ContainSingle().Subject;

        node.Name.Should().Be("Case 01042");
        node.ParentLevelKey.Should().Be(ScopeLevelKeys.Tenant);
        node.ParentScopeId.Should().Be(_fixture.Leaf);
    }

    [Fact]
    public async Task Workspace_ChildrenOfATenant_ArePagedAndSearchable()
    {
        await using var context = _fixture.CreateSampleContext();
        var sut = new WorkspaceScopeHierarchy(context);

        var page = await sut.GetChildrenAsync(ScopeLevelKeys.Tenant, _fixture.Leaf, new FilterParams { PageNumber = 3, PageSize = 100 });
        page.TotalRecords.Should().Be(ScopeHierarchyFixture.WorkspaceCount);
        page.Items.Select(i => i.Name).Should().Equal(Enumerable.Range(200, 100).Select(i => $"Case {i:D5}"));

        var search = await sut.GetChildrenAsync(ScopeLevelKeys.Tenant, _fixture.Leaf, new FilterParams { SearchTerm = "case 0104" });
        search.TotalRecords.Should().Be(10);

        (await sut.GetChildrenAsync(ScopeLevelKeys.Tenant, _fixture.Top, new FilterParams())).TotalRecords.Should().Be(0);
        (await sut.GetChildrenAsync(ScopeLevelKeys.System, ScopeIds.System, new FilterParams())).TotalRecords.Should().Be(0);
    }

    // ── The chain through both ────────────────────────────────────

    [Fact]
    public async Task Chain_FromAWorkspace_IsTwoQueriesColdAndNoneWarm()
    {
        // Arrange
        var authCounter = new CountingCommandInterceptor();
        var sampleCounter = new CountingCommandInterceptor();
        await using var auth = _fixture.CreateAuthContext(authCounter);
        await using var sample = _fixture.CreateSampleContext(sampleCounter);
        var cache = new MemoryCache(new MemoryCacheOptions());
        var scope = new ScopeRef(await _fixture.LevelIdAsync(WorkspaceScopeHierarchy.Key), _fixture.Workspace);

        // Act
        var chain = await CreateService(auth, sample, cache).GetChainAsync(scope);
        var cold = authCounter.Count + sampleCounter.Count;
        authCounter.Reset();
        sampleCounter.Reset();
        var warm = await CreateService(auth, sample, cache).GetChainAsync(scope);

        // Assert
        chain!.Nodes.Select(n => n.Name).Should().Equal("Case 01042", "Leaf", "Level3", "Level2", "Level1", "Top", "System");
        chain.OwningTenant!.Scope.ScopeId.Should().Be(_fixture.Leaf);
        cold.Should().Be(2, "one project read and one recursive tenant query");
        warm.Should().BeSameAs(chain);
        (authCounter.Count + sampleCounter.Count).Should().Be(0);
    }

    [Fact]
    public async Task Chain_FromATenant_IsOneQuery()
    {
        var authCounter = new CountingCommandInterceptor();
        await using var auth = _fixture.CreateAuthContext(authCounter);
        await using var sample = _fixture.CreateSampleContext();

        var chain = await CreateService(auth, sample, new MemoryCache(new MemoryCacheOptions()))
            .GetChainAsync(new ScopeRef(await _fixture.LevelIdAsync(ScopeLevelKeys.Tenant), _fixture.Level1));

        chain!.Nodes.Select(n => n.Name).Should().Equal("Level1", "Top", "System");
        authCounter.Count.Should().Be(1);
    }

    [Fact]
    public async Task Chain_WorkspaceOfAMissingTenant_IsNull()
    {
        await using var auth = _fixture.CreateAuthContext();
        await using var sample = _fixture.CreateSampleContext();

        var chain = await CreateService(auth, sample, new MemoryCache(new MemoryCacheOptions()))
            .GetChainAsync(new ScopeRef(await _fixture.LevelIdAsync(WorkspaceScopeHierarchy.Key), _fixture.OrphanWorkspace));

        chain.Should().BeNull();
    }

    private ScopeChainService CreateService(
        GroundUp.Auth.Data.Postgres.AuthDbContext auth, ProjectTracker.Api.Data.ProjectTrackerDbContext sample, IMemoryCache cache)
        => new(
            _fixture.Levels,
            [new SystemScopeHierarchy(), new FlatTenantHierarchy(), new TenantScopeHierarchy(auth), new WorkspaceScopeHierarchy(sample)],
            cache,
            NullLogger<ScopeChainService>.Instance);
}
