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
/// Unit tests for the setting-level methods of <see cref="SettingsRepository"/> on SQLite in-memory.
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
    public async Task GetLevelIdByNameAsync_ExistingName_ReturnsId()
    {
        // Arrange
        var systemId = await SeedLevelAsync("System");
        await SeedLevelAsync("Tenant", systemId);
        await using var context = CreateContext();

        // Act
        var result = await new SettingsRepository(context, SqliteUniqueConstraintDetector.Instance).GetLevelIdByNameAsync("System");

        // Assert
        result.Should().Be(systemId);
    }

    [Fact]
    public async Task GetLevelIdByNameAsync_UnknownName_ReturnsNull()
    {
        // Arrange
        await SeedLevelAsync("System");
        await using var context = CreateContext();

        // Act
        var result = await new SettingsRepository(context, SqliteUniqueConstraintDetector.Instance).GetLevelIdByNameAsync("Tenant");

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetLevelNameByIdAsync_ExistingId_ReturnsName()
    {
        // Arrange
        var id = await SeedLevelAsync("Tenant");
        await using var context = CreateContext();

        // Act
        var result = await new SettingsRepository(context, SqliteUniqueConstraintDetector.Instance).GetLevelNameByIdAsync(id);

        // Assert
        result.Should().Be("Tenant");
    }

    [Fact]
    public async Task GetLevelNameByIdAsync_UnknownId_ReturnsNull()
    {
        // Arrange
        await using var context = CreateContext();

        // Act
        var result = await new SettingsRepository(context, SqliteUniqueConstraintDetector.Instance).GetLevelNameByIdAsync(Guid.NewGuid());

        // Assert
        result.Should().BeNull();
    }

    private async Task<Guid> SeedLevelAsync(string name, Guid? parentId = null, int displayOrder = 0)
    {
        await using var context = CreateContext();
        var level = new ScopeLevel
        {
            Id = Guid.NewGuid(),
            Key = $"test-{Guid.NewGuid():N}"[..30],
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
