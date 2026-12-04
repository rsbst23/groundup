using FluentAssertions;
using GroundUp.Core.Entities.Scopes;
using GroundUp.Core.Entities.Settings;
using GroundUp.Data.Postgres;
using GroundUp.Repositories.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using GroundUp.Tests.Unit.Repositories;

namespace GroundUp.Tests.Unit.Repositories.Settings;

/// <summary>
/// Unit tests for the level lookups (by key) of <see cref="SettingsRepository"/> on SQLite in-memory.
/// </summary>
public sealed class SettingsRepositoryLevelTests : IDisposable
{
    private readonly SqliteConnection _connection;

    public SettingsRepositoryLevelTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        using var context = CreateContext();
        context.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task GetLevelIdByKeyAsync_ExistingKey_ReturnsId()
    {
        // Arrange
        var systemId = await SeedLevelAsync("System");
        await SeedLevelAsync("Tenant", systemId);
        await using var context = CreateContext();

        // Act
        var result = await new SettingsRepository(context, SqliteUniqueConstraintDetector.Instance).GetLevelIdByKeyAsync("system");

        // Assert
        result.Should().Be(systemId);
    }

    [Fact]
    public async Task GetLevelIdByKeyAsync_UnknownKey_ReturnsNull()
    {
        // Arrange
        await SeedLevelAsync("System");
        await using var context = CreateContext();

        // Act
        var result = await new SettingsRepository(context, SqliteUniqueConstraintDetector.Instance).GetLevelIdByKeyAsync("tenant");

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetLevelKeyByIdAsync_ExistingId_ReturnsKey()
    {
        // Arrange
        var id = await SeedLevelAsync("Tenant");
        await using var context = CreateContext();

        // Act
        var result = await new SettingsRepository(context, SqliteUniqueConstraintDetector.Instance).GetLevelKeyByIdAsync(id);

        // Assert
        result.Should().Be("tenant");
    }

    [Fact]
    public async Task GetLevelKeyByIdAsync_UnknownId_ReturnsNull()
    {
        // Arrange
        await using var context = CreateContext();

        // Act
        var result = await new SettingsRepository(context, SqliteUniqueConstraintDetector.Instance).GetLevelKeyByIdAsync(Guid.NewGuid());

        // Assert
        result.Should().BeNull();
    }

    private async Task<Guid> SeedLevelAsync(string name, Guid? parentId = null, int displayOrder = 0)
    {
        await using var context = CreateContext();
        var level = new ScopeLevel
        {
            Id = Guid.NewGuid(),
            Key = name.ToLowerInvariant(),
            Name = name,
            ParentLevelId = parentId,
            DisplayOrder = displayOrder,
            CreatedAt = DateTime.UtcNow
        };
        context.Set<ScopeLevel>().Add(level);
        await context.SaveChangesAsync();
        return level.Id;
    }

    private TestLevelDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<TestLevelDbContext>()
            .UseSqlite(_connection)
            .Options;
        return new TestLevelDbContext(options);
    }

    private sealed class TestLevelDbContext : GroundUpDbContext
    {
        public TestLevelDbContext(DbContextOptions<TestLevelDbContext> options)
            : base(options) { }
    }
}
