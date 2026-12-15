using FluentAssertions;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Data.Postgres.Scopes;
using GroundUp.Auth.Repositories;
using GroundUp.Auth.Repositories.Scopes;
using GroundUp.Auth.Services.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using GroundUp.Data.Postgres;
using GroundUp.Tests.Host.Teams;
using GroundUp.Tests.Integration.Auth.QueryCounts;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace GroundUp.Tests.Integration.Scopes;

/// <summary>
/// GU-116 design §4: the children a person may open are paged in the database, in a fixed number of
/// queries whatever the number of children. Leaf has 10,000 teams; a quarter of them give Leaf's
/// members a role, and the user is also a member of three others.
/// </summary>
[Collection("ScopeHierarchy")]
public sealed class ScopeListingQueryCountTests : IAsyncLifetime
{
    private const int ImplicitEvery = 4;
    private static readonly int[] MemberTeams = [1, 2, 3];

    // Seeded once for the class: the implicit rows are unique per team
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static bool _seeded;
    private static Guid _userId;
    private static Guid _outsiderId;
    private static Guid _teamLevelId;
    private static Guid _tenantLevelId;
    private static List<Guid> _teamIds = [];

    private readonly ScopeHierarchyFixture _fixture;

    public ScopeListingQueryCountTests(ScopeHierarchyFixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await Gate.WaitAsync();
        try
        {
            if (!_seeded)
            {
                await SeedAsync();
                _seeded = true;
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task SeedAsync()
    {
        _teamLevelId = await _fixture.LevelIdAsync(TeamScopeHierarchy.Key);
        _tenantLevelId = await _fixture.LevelIdAsync(ScopeLevelKeys.Tenant);
        await using (var sample = _fixture.CreateSampleContext())
        {
            _teamIds = sample.Teams.Where(t => t.TenantId == _fixture.Leaf).OrderBy(t => t.Name).Select(t => t.Id).ToList();
        }

        await using var auth = _fixture.CreateAuthContext();
        var suffix = Guid.NewGuid().ToString("N");
        var user = new User { Email = $"lister-{suffix}@example.com", DisplayName = "Lister", IsActive = true };
        var outsider = new User { Email = $"outsider-{suffix}@example.com", DisplayName = "Outsider", IsActive = true };
        var role = new Role
        {
            Name = $"Viewer {suffix}",
            OwnerLevelId = _tenantLevelId,
            OwnerScopeId = _fixture.Leaf,
            AssignableLevelId = _teamLevelId
        };
        auth.AddRange(user, outsider, role);
        var leafMembership = new Membership { User = user, LevelId = _tenantLevelId, ScopeId = _fixture.Leaf };
        auth.Add(leafMembership);
        foreach (var index in MemberTeams)
        {
            auth.Add(new Membership { User = user, LevelId = _teamLevelId, ScopeId = _teamIds[index], ParentMembership = leafMembership });
        }

        for (var index = 0; index < _teamIds.Count; index += ImplicitEvery)
        {
            auth.Add(new ScopeImplicitRole
            {
                LevelId = _teamLevelId,
                ScopeId = _teamIds[index],
                ParentLevelId = _tenantLevelId,
                ParentScopeId = _fixture.Leaf,
                Role = role
            });
        }

        await auth.SaveChangesAsync();
        _userId = user.Id;
        _outsiderId = outsider.Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task List_AMemberOfLeaf_TheImplicitAndTheMemberTeams_InAFixedNumberOfQueries()
    {
        var expected = _teamIds.Count / ImplicitEvery + MemberTeams.Count(i => i % ImplicitEvery != 0);

        var (count, first) = await ListAsync(_userId, new FilterParams { PageNumber = 1, PageSize = 50 });
        var (laterCount, later) = await ListAsync(_userId, new FilterParams { PageNumber = 40, PageSize = 50 });

        first.TotalRecords.Should().Be(expected);
        first.Items.Should().HaveCount(50);
        first.Items.Select(i => i.Name).Should().BeInAscendingOrder(StringComparer.Ordinal);
        first.Items.Take(3).Select(i => i.ScopeId).Should().Equal(_teamIds[0], _teamIds[1], _teamIds[2]);
        later.Items.Should().NotBeEmpty();
        // Memberships, the parent membership, the implicit ids, the hierarchy's count and page
        count.Should().Be(5);
        laterCount.Should().Be(count);
    }

    [Fact]
    public async Task List_Searched_OnlyTheMatchingTeamsTheUserMayOpen()
    {
        var (count, page) = await ListAsync(_userId, new FilterParams { PageSize = 50, SearchTerm = "Case 0000" });

        // Case 00000..00009: the implicit ones (0, 4, 8) and the member ones (1, 2, 3)
        page.Items.Select(i => i.Name).Should().Equal("Case 00000", "Case 00001", "Case 00002", "Case 00003", "Case 00004", "Case 00008");
        count.Should().Be(5);
    }

    [Fact]
    public async Task List_OnlyGivenIds_TheOnesTheUserMayOpen_InTheSameQueries()
    {
        // 0 and 4 implicit, 1 a member team, 5 neither (not kept)
        Guid[] only = [_teamIds[0], _teamIds[1], _teamIds[4], _teamIds[5]];

        var (count, page) = await ListAsync(_userId, new FilterParams { PageSize = 50 }, only);

        page.Items.Select(i => i.ScopeId).Should().Equal(_teamIds[0], _teamIds[1], _teamIds[4]);
        page.TotalRecords.Should().Be(3);
        count.Should().Be(5);
    }

    [Fact]
    public async Task List_OnlyGivenIds_NoneTheUserMayOpen_NoPageQuery()
    {
        var (count, page) = await ListAsync(_userId, new FilterParams { PageSize = 50 }, [_teamIds[5], _teamIds[6]]);

        page.TotalRecords.Should().Be(0);
        // Memberships, the parent membership, the implicit ids; nothing left to page
        count.Should().Be(3);
    }

    [Fact]
    public async Task List_SomeoneOutsideLeaf_Nothing_WithoutReadingTheImplicitIds()
    {
        var (count, page) = await ListAsync(_outsiderId, new FilterParams { PageSize = 50 });

        page.TotalRecords.Should().Be(0);
        // Memberships, the parent membership, the explicit roles counted at Leaf; no implicit ids, no page
        count.Should().Be(3);
    }

    private async Task<(int Count, PaginatedData<GroundUp.Auth.Core.Dtos.ScopeItemDto> Page)> ListAsync(Guid userId, FilterParams filter, IReadOnlyCollection<Guid>? onlyScopeIds = null)
    {
        var counter = new CountingCommandInterceptor();
        await using var sample = _fixture.CreateSampleContext(counter);
        await using var auth = _fixture.CreateAuthContext(counter);
        var levels = new AuthScopeLevels(_fixture.Levels);
        var memberships = new MembershipRepository(auth, new MembershipTreeQuery(auth));
        var userRoles = new UserRoleRepository(auth, new NoTenant(), levels);
        var implicitRoles = new ScopeImplicitRoleRepository(auth, new PostgresUniqueConstraintDetector());
        var lister = new OpenableChildren(memberships, implicitRoles, new ImplicitAccess(implicitRoles, memberships, userRoles, _fixture.Levels));
        var chain = await LeafChainAsync(auth, sample);
        var teamLevel = await _fixture.Levels.GetAsync(TeamScopeHierarchy.Key);
        counter.Reset();

        var page = await lister.ListAsync(userId, teamLevel!, chain, new TeamScopeHierarchy(sample), filter, onlyScopeIds);
        return (counter.Count, page);
    }

    private async Task<ScopeChain> LeafChainAsync(AuthDbContext auth, GroundUp.Tests.Host.Data.HostDbContext sample)
    {
        IScopeHierarchy[] hierarchies = [new GroundUp.Services.Scopes.SystemScopeHierarchy(), new TenantScopeHierarchy(auth), new TeamScopeHierarchy(sample)];
        var chains = new GroundUp.Services.Scopes.ScopeChainService(
            _fixture.Levels, hierarchies, new MemoryCache(new MemoryCacheOptions()), NullLogger<GroundUp.Services.Scopes.ScopeChainService>.Instance);
        return (await chains.GetChainAsync(new ScopeRef(_tenantLevelId, _fixture.Leaf)))!;
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid TenantId => Guid.Empty;
    }
}
