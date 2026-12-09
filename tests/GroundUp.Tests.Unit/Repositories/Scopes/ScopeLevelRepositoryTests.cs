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
        var definitions = WithWorkspace().GetDefinitions();

        // Act
        var result = await SyncAsync(definitions);

        // Assert
        result.Inserted.Should().Equal("system", "tenant", "workspace");
        result.Updated.Should().BeEmpty();
        result.Unregistered.Should().BeEmpty();

        await using var context = CreateContext();
        var levels = await context.Set<ScopeLevel>().AsNoTracking().ToDictionaryAsync(l => l.Key);
        levels["system"].ParentLevelId.Should().BeNull();
        levels["tenant"].ParentLevelId.Should().Be(levels["system"].Id);
        levels["workspace"].ParentLevelId.Should().Be(levels["tenant"].Id);
        levels["tenant"].InheritsRoles.Should().BeTrue();
        levels["tenant"].AllowsNesting.Should().BeTrue();
        levels["workspace"].InheritsRoles.Should().BeFalse();
        levels["workspace"].Name.Should().Be("Workspace");
        levels["workspace"].DisplayOrder.Should().Be(2);
    }

    [Fact]
    public async Task SyncAsync_SecondRunWithSameDefinitions_ChangesNothing()
    {
        // Arrange
        var definitions = WithWorkspace().GetDefinitions();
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
        await SyncAsync(WithWorkspace().GetDefinitions());
        var idsBefore = await GetIdsAsync();
        var changed = new ScopeLevelOptions();
        new ScopeLevelBuilder(changed).AddLevel(
            "workspace", "Case", ScopeLevelKeys.Tenant, inheritsRoles: true, allowsNesting: true, description: "A case",
            membershipRule: MembershipRule.None);

        // Act
        var result = await SyncAsync(changed.GetDefinitions());

        // Assert
        result.Updated.Should().Equal("workspace");
        await using var context = CreateContext();
        var workspace = await context.Set<ScopeLevel>().AsNoTracking().SingleAsync(l => l.Key == "workspace");
        workspace.Id.Should().Be(idsBefore["workspace"]);
        workspace.Name.Should().Be("Case");
        workspace.Description.Should().Be("A case");
        workspace.InheritsRoles.Should().BeTrue();
        workspace.AllowsNesting.Should().BeTrue();
        workspace.MembershipRule.Should().Be(MembershipRule.None);
    }

    [Fact]
    public async Task SyncAsync_ChangedParent_RepointsTheLevel()
    {
        // Arrange: "folder" under workspace, then moved under tenant
        var first = WithWorkspace();
        new ScopeLevelBuilder(first).AddLevel("folder", "Folder", "workspace", inheritsRoles: true);
        await SyncAsync(first.GetDefinitions());

        var second = WithWorkspace();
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
        await SyncAsync(WithWorkspace().GetDefinitions());

        // Act: the application no longer registers the workspace level
        var result = await SyncAsync(new ScopeLevelOptions().GetDefinitions());

        // Assert
        result.Unregistered.Should().Equal("workspace");
        (await GetIdsAsync()).Should().ContainKey("workspace");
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
        await SyncAsync(WithWorkspace().GetDefinitions());
        await using var context = CreateContext();

        // Act
        var levels = await new ScopeLevelRepository(context, SqliteUniqueConstraintDetector.Instance).GetAllAsync();

        // Assert
        levels.Select(l => l.Key).Should().Equal("system", "tenant", "workspace");
        levels[1].ParentLevelId.Should().Be(levels[0].Id);
    }

    private static ScopeLevelOptions WithWorkspace()
    {
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options).AddLevel("workspace", "Workspace", ScopeLevelKeys.Tenant, inheritsRoles: false);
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
