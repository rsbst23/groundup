using FluentAssertions;
using GroundUp.Core.Entities.Scopes;
using GroundUp.Core.Entities.Settings;
using GroundUp.Core.Scopes;
using GroundUp.Data.Postgres;
using GroundUp.Repositories.Scopes;
using ProjectTracker.Api.Data;
using GroundUp.Services.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Testcontainers.PostgreSql;

namespace GroundUp.Tests.Integration.Scopes;

/// <summary>
/// The shared level table on real Postgres (GU-105 Requirement 1): the sync of registered levels,
/// two instances syncing at once, and the sample migration that turns <c>SettingLevels</c> into
/// <c>ScopeLevels</c> without losing rows or the settings that point at them.
/// </summary>
public sealed class ScopeLevelPostgresTests : IAsyncLifetime
{
    private const string MigrationBeforeScopeLevels = "20260524221608_AddBootstrapStateAndSetupTransactionLog";
    private const string MigrationBeforeScopeRequired = "20261204195319_ScopeLevels";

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

    [Fact]
    public async Task Migration_FromSettingLevels_KeepsRowsLinksAndSetsKeysAndTenantFlags()
    {
        // Arrange: the schema before GU-105, with levels, a definition allowed at Tenant and a System value
        await using (var context = CreateContext())
        {
            await context.GetService<IMigrator>().MigrateAsync(MigrationBeforeScopeLevels);
        }

        var systemId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var customA = Guid.NewGuid();
        var customB = Guid.NewGuid();
        var definitionId = Guid.NewGuid();
        await using (var context = CreateContext())
        {
            await context.Database.ExecuteSqlRawAsync($"""
                INSERT INTO "SettingLevels" ("Id", "Name", "ParentId", "DisplayOrder", "CreatedAt") VALUES
                    ('{systemId}', 'System', NULL, 0, now() - interval '3 minutes'),
                    ('{tenantId}', 'Tenant', '{systemId}', 1, now() - interval '2 minutes'),
                    ('{customA}', 'My Level!', '{tenantId}', 2, now() - interval '1 minute'),
                    ('{customB}', 'my level', '{tenantId}', 3, now());
                INSERT INTO "SettingDefinitions" ("Id", "Key", "DataType", "DisplayName", "CreatedAt")
                    VALUES ('{definitionId}', 'test.migration', 0, 'Migration test', now());
                INSERT INTO "SettingDefinitionLevels" ("Id", "SettingDefinitionId", "SettingLevelId")
                    VALUES ('{Guid.NewGuid()}', '{definitionId}', '{tenantId}');
                INSERT INTO "SettingValues" ("Id", "SettingDefinitionId", "LevelId", "ScopeId", "Value", "CreatedAt")
                    VALUES ('{Guid.NewGuid()}', '{definitionId}', '{systemId}', NULL, 'kept', now());
                """);
        }

        // Act
        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }

        // Assert
        await using var check = CreateContext();
        var levels = await check.Set<ScopeLevel>().AsNoTracking().ToDictionaryAsync(l => l.Id);
        levels.Should().HaveCount(4);
        levels[systemId].Key.Should().Be("system");
        levels[tenantId].Key.Should().Be("tenant");
        levels[tenantId].ParentLevelId.Should().Be(systemId);
        levels[tenantId].InheritsRoles.Should().BeTrue();
        levels[tenantId].AllowsNesting.Should().BeTrue();
        levels[systemId].InheritsRoles.Should().BeFalse();
        levels[customA].Key.Should().Be("my-level");
        levels[customB].Key.Should().Be($"my-level-{customB.ToString()[..8]}");
        levels[customA].ParentLevelId.Should().Be(tenantId);

        var link = await check.Set<SettingDefinitionLevel>().AsNoTracking().SingleAsync(l => l.SettingDefinitionId == definitionId);
        link.LevelId.Should().Be(tenantId);
        var value = await check.Set<SettingValue>().AsNoTracking().SingleAsync(v => v.SettingDefinitionId == definitionId);
        value.LevelId.Should().Be(systemId);
        value.Value.Should().Be("kept");

        // The sync then recognizes the migrated rows by key instead of inserting new ones
        var sync = await SyncAsync();
        sync.Inserted.Should().BeEmpty();
        sync.Unregistered.Should().BeEquivalentTo(["my-level", $"my-level-{customB.ToString()[..8]}"]);
    }

    [Fact]
    public async Task Migration_SettingValueScopeRequired_KeepsNewestSystemRowAndDropsUnreachableRows()
    {
        // Arrange: the schema just before the scope column became required
        await using (var context = CreateContext())
        {
            await context.GetService<IMigrator>().MigrateAsync(MigrationBeforeScopeRequired);
        }

        var systemId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var definitionId = Guid.NewGuid();
        var olderSystemValue = Guid.NewGuid();
        var newerSystemValue = Guid.NewGuid();
        var tenantValue = Guid.NewGuid();
        var unreachableValue = Guid.NewGuid();
        var someTenant = Guid.NewGuid();
        await using (var context = CreateContext())
        {
            await context.Database.ExecuteSqlRawAsync($"""
                INSERT INTO "ScopeLevels" ("Id", "Key", "Name", "ParentLevelId", "InheritsRoles", "AllowsNesting", "DisplayOrder", "CreatedAt") VALUES
                    ('{systemId}', 'system', 'System', NULL, FALSE, FALSE, 0, now()),
                    ('{tenantId}', 'tenant', 'Tenant', '{systemId}', TRUE, TRUE, 1, now());
                INSERT INTO "SettingDefinitions" ("Id", "Key", "DataType", "DisplayName", "CreatedAt")
                    VALUES ('{definitionId}', 'test.scope', 0, 'Scope test', now());
                INSERT INTO "SettingValues" ("Id", "SettingDefinitionId", "LevelId", "ScopeId", "Value", "CreatedAt", "UpdatedAt") VALUES
                    ('{olderSystemValue}', '{definitionId}', '{systemId}', NULL, 'older', now() - interval '2 hours', NULL),
                    ('{newerSystemValue}', '{definitionId}', '{systemId}', NULL, 'newer', now() - interval '3 hours', now() - interval '1 hour'),
                    ('{tenantValue}', '{definitionId}', '{tenantId}', '{someTenant}', 'tenant', now(), NULL),
                    ('{unreachableValue}', '{definitionId}', '{tenantId}', NULL, 'unreachable', now(), NULL);
                """);
        }

        // Act
        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }

        // Assert
        await using var check = CreateContext();
        var values = await check.Set<SettingValue>().AsNoTracking()
            .Where(v => v.SettingDefinitionId == definitionId)
            .ToDictionaryAsync(v => v.Id);
        values.Keys.Should().BeEquivalentTo([newerSystemValue, tenantValue]);
        values[newerSystemValue].ScopeId.Should().Be(ScopeIds.System);
        values[newerSystemValue].Value.Should().Be("newer");
        values[tenantValue].ScopeId.Should().Be(someTenant);

        // The unique index now holds for System values: a second System row is refused
        var act = () => check.Database.ExecuteSqlRawAsync($"""
            INSERT INTO "SettingValues" ("Id", "SettingDefinitionId", "LevelId", "ScopeId", "Value", "CreatedAt")
            VALUES ('{Guid.NewGuid()}', '{definitionId}', '{systemId}', '{ScopeIds.System}', 'duplicate', now());
            """);
        await act.Should().ThrowAsync<Npgsql.PostgresException>().Where(e => e.SqlState == "23505");
    }

    private async Task<GroundUp.Data.Abstractions.ScopeLevelSyncResult> SyncAsync()
    {
        await using var context = CreateContext();
        return await new ScopeLevelRepository(context, new PostgresUniqueConstraintDetector())
            .SyncAsync(new ScopeLevelOptions().GetDefinitions());
    }

    private ProjectTrackerDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ProjectTrackerDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;
        return new ProjectTrackerDbContext(options);
    }
}
