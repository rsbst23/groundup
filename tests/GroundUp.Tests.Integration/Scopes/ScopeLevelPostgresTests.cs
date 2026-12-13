using FluentAssertions;
using GroundUp.Core.Entities.Scopes;
using GroundUp.Data.Postgres;
using GroundUp.Repositories.Scopes;
using GroundUp.Tests.Host.Data;
using GroundUp.Services.Scopes;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace GroundUp.Tests.Integration.Scopes;

/// <summary>
/// The shared level table on real Postgres (GU-105 Requirement 1): the sync of registered levels,
/// and two instances syncing at once.
/// </summary>
public sealed class ScopeLevelPostgresTests : IAsyncLifetime
{
    private PostgreSqlContainer _postgres = null!;

    public async Task InitializeAsync()
    {
        _postgres = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
        await _postgres.StartAsync();
    }

    public async Task DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    public async Task SyncAsync_OnMigratedDatabase_CreatesSystemAndTenantAndIsIdempotent()
    {
        // Arrange
        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }

        // Act
        var first = await SyncAsync();
        var second = await SyncAsync();

        // Assert
        first.Inserted.Should().Equal("system", "tenant");
        second.Inserted.Should().BeEmpty();
        second.Updated.Should().BeEmpty();

        await using var check = CreateContext();
        var levels = await check.Set<ScopeLevel>().AsNoTracking().ToDictionaryAsync(l => l.Key);
        levels.Should().HaveCount(2);
        levels["tenant"].ParentLevelId.Should().Be(levels["system"].Id);
        levels["tenant"].InheritsRoles.Should().BeTrue();
        levels["tenant"].AllowsNesting.Should().BeTrue();
        levels["system"].CreatedAt.Should().BeAfter(DateTime.UtcNow.AddMinutes(-5), "the audit interceptor or the repository sets it");
    }

    [Fact]
    public async Task SyncAsync_TwoInstancesAtOnce_BothSucceedAndEachLevelExistsOnce()
    {
        // Arrange
        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SyncAsync()));

        // Assert
        results.SelectMany(r => r.Inserted).Should().Contain(["system", "tenant"]);
        await using var check = CreateContext();
        (await check.Set<ScopeLevel>().CountAsync()).Should().Be(2);
    }

    private async Task<GroundUp.Data.Abstractions.ScopeLevelSyncResult> SyncAsync()
    {
        await using var context = CreateContext();
        return await new ScopeLevelRepository(context, new PostgresUniqueConstraintDetector())
            .SyncAsync(new ScopeLevelOptions().GetDefinitions());
    }

    private HostDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;
        return new HostDbContext(options);
    }
}
