using FluentAssertions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using GroundUp.Services.Scopes;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GroundUp.Tests.Unit.Services.Scopes;

/// <summary>
/// Tests for <see cref="ScopeChainService"/>: the walk through the hierarchies, the level rules, the
/// depth limit, caching, and which hierarchy serves a level (GU-105 Requirement 2).
/// </summary>
public sealed class ScopeChainServiceTests
{
    private static readonly ScopeLevelDto System = new(Guid.NewGuid(), "system", "System", null, null, false, false, 0);
    private static readonly ScopeLevelDto Tenant = new(Guid.NewGuid(), "tenant", "Tenant", null, System.Id, true, true, 1);
    private static readonly ScopeLevelDto Workspace = new(Guid.NewGuid(), "workspace", "Workspace", null, Tenant.Id, false, false, 2);

    private readonly IScopeLevelRegistry _registry = Substitute.For<IScopeLevelRegistry>();
    private readonly FakeHierarchy _tenants = new("tenant");
    private readonly FakeHierarchy _workspaces = new("workspace");
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());

    private readonly Guid _acme = Guid.NewGuid();
    private readonly Guid _acmeWest = Guid.NewGuid();
    private readonly Guid _case1042 = Guid.NewGuid();

    public ScopeChainServiceTests()
    {
        foreach (var level in new[] { System, Tenant, Workspace })
        {
            _registry.GetAsync(level.Id, Arg.Any<CancellationToken>()).Returns(level);
            _registry.GetAsync(level.Key, Arg.Any<CancellationToken>()).Returns(level);
        }

        _tenants.Add(_acmeWest, "Acme West", "tenant", _acme);
        _tenants.Add(_acme, "Acme", "system", ScopeIds.System);
        _tenants.AncestorsInOneRead = true;
        _workspaces.Add(_case1042, "Case 1042", "tenant", _acmeWest);
    }

    private ScopeChainService Create(params IScopeHierarchy[] extra)
        => new(_registry, [new SystemScopeHierarchy(), _tenants, _workspaces, .. extra], _cache, NullLogger<ScopeChainService>.Instance);

    [Fact]
    public async Task GetChainAsync_System_IsSystemAlone()
    {
        var chain = await Create().GetChainAsync(new ScopeRef(System.Id, ScopeIds.System));

        chain!.Nodes.Should().ContainSingle();
        chain.Scope.LevelKey.Should().Be("system");
        chain.Scope.Name.Should().Be("System");
        chain.Scope.Parent.Should().BeNull();
        chain.OwningTenant.Should().BeNull();
    }

    [Fact]
    public async Task GetChainAsync_Workspace_WalksTenantsUpToSystemMostSpecificFirst()
    {
        var chain = await Create().GetChainAsync(new ScopeRef(Workspace.Id, _case1042));

        chain!.Nodes.Select(n => n.Name).Should().Equal("Case 1042", "Acme West", "Acme", "System");
        chain.Nodes.Select(n => n.LevelKey).Should().Equal("workspace", "tenant", "tenant", "system");
        chain.Nodes[0].Parent.Should().Be(new ScopeRef(Tenant.Id, _acmeWest));
        chain.Nodes[1].Parent.Should().Be(new ScopeRef(Tenant.Id, _acme));
        chain.Nodes[2].Parent.Should().Be(new ScopeRef(System.Id, ScopeIds.System));
        chain.OwningTenant!.Scope.ScopeId.Should().Be(_acmeWest);
    }

    [Fact]
    public async Task GetChainAsync_TenantAncestorsReturnedOneAtATime_GivesTheSameChain()
    {
        _tenants.AncestorsInOneRead = false;

        var chain = await Create().GetChainAsync(new ScopeRef(Tenant.Id, _acmeWest));

        chain!.Nodes.Select(n => n.Name).Should().Equal("Acme West", "Acme", "System");
    }

    [Fact]
    public async Task GetChainAsync_OneReadPerLevel()
    {
        await Create().GetChainAsync(new ScopeRef(Workspace.Id, _case1042));

        _workspaces.AncestorCalls.Should().Be(1);
        _tenants.AncestorCalls.Should().Be(1);
    }

    [Fact]
    public async Task GetChainAsync_UnknownScope_IsNull()
    {
        (await Create().GetChainAsync(new ScopeRef(Workspace.Id, Guid.NewGuid()))).Should().BeNull();
    }

    [Fact]
    public async Task GetChainAsync_WorkspaceOfUnknownTenant_IsNull()
    {
        var orphan = Guid.NewGuid();
        _workspaces.Add(orphan, "Orphan", "tenant", Guid.NewGuid());

        (await Create().GetChainAsync(new ScopeRef(Workspace.Id, orphan))).Should().BeNull();
    }

    [Fact]
    public async Task GetChainAsync_UnregisteredLevel_IsNull()
    {
        _registry.GetAsync(Arg.Is<Guid>(id => id != System.Id && id != Tenant.Id && id != Workspace.Id), Arg.Any<CancellationToken>())
            .Returns((ScopeLevelDto?)null);

        (await Create().GetChainAsync(new ScopeRef(Guid.NewGuid(), Guid.NewGuid()))).Should().BeNull();
    }

    [Fact]
    public async Task GetChainAsync_LevelWithoutHierarchy_IsNull()
    {
        var service = new ScopeChainService(_registry, [new SystemScopeHierarchy(), _tenants], _cache, NullLogger<ScopeChainService>.Instance);

        (await service.GetChainAsync(new ScopeRef(Workspace.Id, _case1042))).Should().BeNull();
    }

    [Fact]
    public async Task GetChainAsync_ParentAtALevelTheRegistrationsDoNotAllow_IsNull()
    {
        // A tenant may not sit under a workspace
        var odd = Guid.NewGuid();
        _tenants.Add(odd, "Odd", "workspace", _case1042);

        (await Create().GetChainAsync(new ScopeRef(Tenant.Id, odd))).Should().BeNull();
    }

    [Fact]
    public async Task GetChainAsync_SameLevelParentWithoutNesting_IsNull()
    {
        // Workspaces do not nest
        var child = Guid.NewGuid();
        _workspaces.Add(child, "Sub", "workspace", _case1042);

        (await Create().GetChainAsync(new ScopeRef(Workspace.Id, child))).Should().BeNull();
    }

    [Fact]
    public async Task GetChainAsync_TopScopeWithoutParentBelowSystem_IsNull()
    {
        var floating = Guid.NewGuid();
        _tenants.Add(floating, "Floating", null, null);

        (await Create().GetChainAsync(new ScopeRef(Tenant.Id, floating))).Should().BeNull();
    }

    [Fact]
    public async Task GetChainAsync_Cycle_StopsAtTheDepthLimitAndIsNull()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        _tenants.Add(a, "A", "tenant", b);
        _tenants.Add(b, "B", "tenant", a);
        _tenants.AncestorsInOneRead = false;

        var chain = await Create().GetChainAsync(new ScopeRef(Tenant.Id, a));

        chain.Should().BeNull();
        _tenants.AncestorCalls.Should().BeLessThanOrEqualTo(IScopeChainService.MaxDepth + 1);
    }

    [Fact]
    public async Task GetChainAsync_SecondCall_ComesFromTheCache()
    {
        var scope = new ScopeRef(Workspace.Id, _case1042);
        await Create().GetChainAsync(scope);

        var again = await Create().GetChainAsync(scope);

        again.Should().NotBeNull();
        _workspaces.AncestorCalls.Should().Be(1);
    }

    [Fact]
    public async Task Evict_NextCallWalksAgain()
    {
        var scope = new ScopeRef(Workspace.Id, _case1042);
        var service = Create();
        await service.GetChainAsync(scope);

        service.Evict(scope);
        await service.GetChainAsync(scope);

        _workspaces.AncestorCalls.Should().Be(2);
    }

    [Fact]
    public async Task GetChainAsync_UnknownScope_IsNotCached()
    {
        var missing = Guid.NewGuid();
        var service = Create();
        await service.GetChainAsync(new ScopeRef(Workspace.Id, missing));

        _workspaces.Add(missing, "Late", "tenant", _acmeWest);

        (await service.GetChainAsync(new ScopeRef(Workspace.Id, missing))).Should().NotBeNull();
    }

    [Fact]
    public void SelectHierarchies_FlatTenantNeverWinsOverAnotherTenantHierarchy()
    {
        var real = new FakeHierarchy("tenant");

        ScopeChainService.SelectHierarchies([real, new FlatTenantHierarchy()])["tenant"].Should().BeSameAs(real);
        ScopeChainService.SelectHierarchies([new FlatTenantHierarchy(), real])["tenant"].Should().BeSameAs(real);
        ScopeChainService.SelectHierarchies([new FlatTenantHierarchy()])["tenant"].Should().BeOfType<FlatTenantHierarchy>();
    }

    [Fact]
    public void SelectHierarchies_OtherLevels_LastRegistrationWins()
    {
        var first = new FakeHierarchy("workspace");
        var second = new FakeHierarchy("workspace");

        ScopeChainService.SelectHierarchies([first, second])["workspace"].Should().BeSameAs(second);
    }

    /// <summary>An in-memory hierarchy that counts its reads.</summary>
    private sealed class FakeHierarchy : IScopeHierarchy
    {
        private readonly Dictionary<Guid, ScopeNodeInfo> _nodes = new();

        public FakeHierarchy(string levelKey) => LevelKey = levelKey;

        public string LevelKey { get; }

        public bool AncestorsInOneRead { get; set; }

        public int AncestorCalls { get; private set; }

        public void Add(Guid id, string name, string? parentLevelKey, Guid? parentScopeId)
            => _nodes[id] = new ScopeNodeInfo(id, name, parentLevelKey, parentScopeId);

        public Task<IReadOnlyList<ScopeNodeInfo>> GetAncestorsAsync(Guid scopeId, CancellationToken cancellationToken = default)
        {
            AncestorCalls++;
            var result = new List<ScopeNodeInfo>();
            var id = scopeId;
            while (_nodes.TryGetValue(id, out var node) && result.Count <= IScopeChainService.MaxDepth + 1)
            {
                result.Add(node);
                if (!AncestorsInOneRead || node.ParentLevelKey != LevelKey || node.ParentScopeId is not { } parent)
                {
                    break;
                }

                id = parent;
            }

            return Task.FromResult<IReadOnlyList<ScopeNodeInfo>>(result);
        }

        public Task<IReadOnlyList<ScopeNodeInfo>> GetNodesAsync(IReadOnlyCollection<Guid> scopeIds, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ScopeNodeInfo>>(scopeIds.Where(_nodes.ContainsKey).Select(id => _nodes[id]).ToList());

        public Task<PaginatedData<ScopeNodeInfo>> GetChildrenAsync(
            string parentLevelKey, Guid parentScopeId, FilterParams filter, CancellationToken cancellationToken = default)
            => Task.FromResult(ScopeNodePages.Empty(filter));

        public Task<IReadOnlyList<ScopeNodeInfo>> SearchAsync(string term, int limit, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ScopeNodeInfo>>([]);
    }
}
