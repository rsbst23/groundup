using FluentAssertions;
using GroundUp.Core.Entities.Scopes;
using GroundUp.Core.Scopes;
using GroundUp.Data.Postgres;
using GroundUp.Repositories.Scopes;
using GroundUp.Services.Scopes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Unit.Repositories.Scopes;

/// <summary>
/// Unit tests for <see cref="ScopeLevelRepository"/> on SQLite in-memory: the sync of registered levels
/// to the level table (GU-105 Requirement 1.3).
/// </summary>
public sealed class ScopeLevelRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;

    public ScopeLevelRepositoryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        using var context = CreateContext();
        context.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task SyncAsync_EmptyTable_InsertsEveryLevelWithParents()
    {
        // Arrange
        var definitions = WithTeam().GetDefinitions();

        // Act
        var result = await SyncAsync(definitions);

        // Assert
        result.Inserted.Should().Equal("system", "tenant", "team");
        result.Updated.Should().BeEmpty();
        result.Unregistered.Should().BeEmpty();

        await using var context = CreateContext();
        var levels = await context.Set<ScopeLevel>().AsNoTracking().ToDictionaryAsync(l => l.Key);
        levels["system"].ParentLevelId.Should().BeNull();
        levels["tenant"].ParentLevelId.Should().Be(levels["system"].Id);
        levels["team"].ParentLevelId.Should().Be(levels["tenant"].Id);
        levels["tenant"].InheritsRoles.Should().BeTrue();
        levels["tenant"].AllowsNesting.Should().BeTrue();
        levels["team"].InheritsRoles.Should().BeFalse();
        levels["team"].Name.Should().Be("Team");
        levels["team"].DisplayOrder.Should().Be(2);
    }

    [Fact]
    public async Task SyncAsync_SecondRunWithSameDefinitions_ChangesNothing()
    {
        // Arrange
        var definitions = WithTeam().GetDefinitions();
        await SyncAsync(definitions);
        var idsBefore = await GetIdsAsync();

        // Act
        var result = await SyncAsync(definitions);

        // Assert
        result.Inserted.Should().BeEmpty();
        result.Updated.Should().BeEmpty();
        (await GetIdsAsync()).Should().BeEquivalentTo(idsBefore);
    }

    [Fact]
    public async Task SyncAsync_ChangedRegistration_UpdatesNameFlagsAndKeepsId()
    {
        // Arrange
        await SyncAsync(WithTeam().GetDefinitions());
        var idsBefore = await GetIdsAsync();
        var changed = new ScopeLevelOptions();
        new ScopeLevelBuilder(changed).AddLevel(
            "team", "Case", ScopeLevelKeys.Tenant, inheritsRoles: true, allowsNesting: true, description: "A case",
            membershipRule: MembershipRule.None);

        // Act
        var result = await SyncAsync(changed.GetDefinitions());

        // Assert
        result.Updated.Should().Equal("team");
        await using var context = CreateContext();
        var team = await context.Set<ScopeLevel>().AsNoTracking().SingleAsync(l => l.Key == "team");
        team.Id.Should().Be(idsBefore["team"]);
        team.Name.Should().Be("Case");
        team.Description.Should().Be("A case");
        team.InheritsRoles.Should().BeTrue();
        team.AllowsNesting.Should().BeTrue();
        team.MembershipRule.Should().Be(MembershipRule.None);
    }

    [Fact]
    public async Task SyncAsync_ChangedParent_RepointsTheLevel()
    {
        // Arrange: "folder" under team, then moved under tenant
        var first = WithTeam();
        new ScopeLevelBuilder(first).AddLevel("folder", "Folder", "team", inheritsRoles: true);
        await SyncAsync(first.GetDefinitions());

        var second = WithTeam();
        new ScopeLevelBuilder(second).AddLevel("folder", "Folder", ScopeLevelKeys.Tenant, inheritsRoles: true);

        // Act
        var result = await SyncAsync(second.GetDefinitions());

        // Assert
        result.Updated.Should().Contain("folder");
        var ids = await GetIdsAsync();
        await using var context = CreateContext();
        var folder = await context.Set<ScopeLevel>().AsNoTracking().SingleAsync(l => l.Key == "folder");
        folder.ParentLevelId.Should().Be(ids["tenant"]);
    }

    [Fact]
    public async Task SyncAsync_RowWithoutRegistration_IsLeftAloneAndReported()
    {
        // Arrange
        await SyncAsync(WithTeam().GetDefinitions());

        // Act: the application no longer registers the team level
        var result = await SyncAsync(new ScopeLevelOptions().GetDefinitions());

        // Assert
        result.Unregistered.Should().Equal("team");
        (await GetIdsAsync()).Should().ContainKey("team");
    }

    [Fact]
    public async Task SyncAsync_ParentMissingFromDefinitions_Throws()
    {
        // Arrange: a definition whose parent is neither in the table nor earlier in the list
        var definitions = new[]
        {
            new ScopeLevelDefinition("orphan", "Orphan", "nowhere", false, false, 0)
        };

        // Act
        var act = () => SyncAsync(definitions);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*'nowhere'*");
    }

    [Fact]
    public async Task GetAllAsync_ReturnsLevelsByDisplayOrder()
    {
        // Arrange
        await SyncAsync(WithTeam().GetDefinitions());
        await using var context = CreateContext();

        // Act
        var levels = await new ScopeLevelRepository(context, SqliteUniqueConstraintDetector.Instance).GetAllAsync();

        // Assert
        levels.Select(l => l.Key).Should().Equal("system", "tenant", "team");
        levels[1].ParentLevelId.Should().Be(levels[0].Id);
    }

    private static ScopeLevelOptions WithTeam()
    {
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options).AddLevel("team", "Team", ScopeLevelKeys.Tenant, inheritsRoles: false);
        return options;
    }

    private async Task<GroundUp.Data.Abstractions.ScopeLevelSyncResult> SyncAsync(IReadOnlyList<ScopeLevelDefinition> definitions)
    {
        await using var context = CreateContext();
        return await new ScopeLevelRepository(context, SqliteUniqueConstraintDetector.Instance).SyncAsync(definitions);
    }

    private async Task<Dictionary<string, Guid>> GetIdsAsync()
    {
        await using var context = CreateContext();
        return await context.Set<ScopeLevel>().AsNoTracking().ToDictionaryAsync(l => l.Key, l => l.Id);
    }

    private TestScopeDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<TestScopeDbContext>()
            .UseSqlite(_connection)
            .Options;
        return new TestScopeDbContext(options);
    }

    private sealed class TestScopeDbContext : GroundUpDbContext
    {
        public TestScopeDbContext(DbContextOptions<TestScopeDbContext> options)
            : base(options) { }
    }
}
