using FluentAssertions;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Data.Postgres.Scopes;
using GroundUp.Auth.Repositories;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Services.Scopes;
using GroundUp.Tests.Host.Teams;
using GroundUp.Tests.Integration.Auth.QueryCounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GroundUp.Tests.Integration.Scopes;

/// <summary>
/// GU-117 design §3: resolving an address costs a fixed number of queries, the same for a top-level
/// organization as for one five levels deep. The caller is a member of both (the entry rule's first
/// database read answers); chains are read cold. On Postgres, counted.
/// </summary>
[Collection("ScopeHierarchy")]
public sealed class ScopeResolveQueryCountTests : IAsyncLifetime
{
    private readonly ScopeHierarchyFixture _fixture;
    private Guid _userId;
    private string _topSlug = string.Empty;
    private string _leafSlug = string.Empty;

    public ScopeResolveQueryCountTests(ScopeHierarchyFixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await using var auth = _fixture.CreateAuthContext();
        var tenantLevel = await _fixture.LevelIdAsync(ScopeLevelKeys.Tenant);
        var teamLevel = await _fixture.LevelIdAsync(TeamScopeHierarchy.Key);
        var user = new User { Email = $"resolver-{Guid.NewGuid():N}@example.com", DisplayName = "Resolver", IsActive = true };
        auth.Users.Add(user);
        var top = new Membership { User = user, LevelId = tenantLevel, ScopeId = _fixture.Top };
        var leaf = new Membership { User = user, LevelId = tenantLevel, ScopeId = _fixture.Leaf };
        auth.AddRange(top, leaf, new Membership { User = user, LevelId = teamLevel, ScopeId = _fixture.Team, ParentMembership = leaf });
        await auth.SaveChangesAsync();
        _userId = user.Id;
        _topSlug = await auth.Tenants.Where(t => t.Id == _fixture.Top).Select(t => t.Slug).SingleAsync();
        _leafSlug = await auth.Tenants.Where(t => t.Id == _fixture.Leaf).Select(t => t.Slug).SingleAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Resolve_TopAndDeepOrganization_SameQueries()
    {
        var top = await CountAsync(_topSlug, null, null);
        var leaf = await CountAsync(_leafSlug, null, null);

        top.Success.Should().BeTrue();
        leaf.Success.Should().BeTrue();
        leaf.Count.Should().Be(top.Count, "the chain is one recursive query at any depth");
        // The slug, the chain, the membership
        top.Count.Should().Be(3);
    }

    [Fact]
    public async Task Resolve_ATeamByKey_TwoMoreQueriesThanItsOrganization()
    {
        var organization = await CountAsync(_leafSlug, null, null);
        var team = await CountAsync(_leafSlug, TeamScopeHierarchy.Key, "C01042");

        team.Success.Should().BeTrue();
        // The key, and the team's own node at the head of its chain
        team.Count.Should().Be(organization.Count + 2);
    }

    private async Task<(bool Success, int Count)> CountAsync(string slug, string? level, string? key)
    {
        var counter = new CountingCommandInterceptor();
        await using var sample = _fixture.CreateSampleContext(counter);
        await using var auth = _fixture.CreateAuthContext(counter);
        IScopeHierarchy[] hierarchies = [new SystemScopeHierarchy(), new TenantScopeHierarchy(auth), new TeamScopeHierarchy(sample)];
        var chains = new ScopeChainService(_fixture.Levels, hierarchies, new MemoryCache(new MemoryCacheOptions()), NullLogger<ScopeChainService>.Instance);
        var user = Substitute.For<ICurrentUser>();
        user.UserId.Returns(_userId);
        var directory = new ScopeDirectoryService(
            user,
            _fixture.Levels,
            chains,
            hierarchies,
            new MembershipRepository(auth, new MembershipTreeQuery(auth)),
            Substitute.For<IPermissionService>(),
            Substitute.For<ICurrentScope>(),
            host: new HostResolvedTenant());
        counter.Reset();

        var result = await directory.ResolveAsync(slug, level, key);
        return (result.Success, counter.Count);
    }
}
