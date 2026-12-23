using System.Text.Json;
using FluentAssertions;
using GroundUp.Audit.Core;
using GroundUp.Audit.Data.Postgres;
using GroundUp.Core.Models;
using GroundUp.Data.Abstractions;
using GroundUp.Tests.Host.Data;
using GroundUp.Tests.Integration.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GroundUp.Tests.Integration.Audit;

/// <summary>
/// GU-39 on a real Postgres: the audit module's own migrations (own history table, beside the app's or in a database of
/// its own), an entry written once per event, a record's history in order, and the list's filters by organization.
/// </summary>
[Collection("Postgres")]
public sealed class AuditPostgresTests
{
    private static readonly DateTime T0 = new(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
    private readonly PostgresFixture _fixture;

    public AuditPostgresTests(PostgresFixture fixture)
    {
        _fixture = fixture;
    }

    private string NewDatabaseName() => $"audit_{Guid.NewGuid():N}";

    private string ConnectionTo(string database)
        => new NpgsqlConnectionStringBuilder(_fixture.ConnectionString) { Database = database }.ConnectionString;

    /// <summary>The audit module on <paramref name="connectionString"/>, migrated by its migrator.</summary>
    private static async Task<ServiceProvider> AuditOnAsync(string connectionString)
    {
        var services = new ServiceCollection();
        services.AddGroundUpAuditPostgres(connectionString);
        var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        foreach (var migrator in scope.ServiceProvider.GetServices<IDatabaseMigrator>())
            await migrator.MigrateAsync();
        return provider;
    }

    private static async Task<List<string>> TablesAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT tablename FROM pg_tables WHERE schemaname = 'public' ORDER BY 1", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var tables = new List<string>();
        while (await reader.ReadAsync())
            tables.Add(reader.GetString(0));
        return tables;
    }

    private static AuditEntryDto Entry(Guid? tenant, int minutes, string action = AuditActions.Updated, string label = "WEB-1", string recordId = "r1", Guid? eventId = null)
    {
        using var values = JsonDocument.Parse("""[{"field":"priority","oldValue":1,"newValue":4}]""");
        return new AuditEntryDto(Guid.Empty, eventId ?? Guid.NewGuid(), tenant, Guid.NewGuid(), "Dana", T0.AddMinutes(minutes), "corr-1",
            "Issue", recordId, label, action, null, values.RootElement.Clone());
    }

    private static async Task<T> WithRepositoryAsync<T>(ServiceProvider provider, Func<IAuditRepository, Task<T>> use)
    {
        await using var scope = provider.CreateAsyncScope();
        return await use(scope.ServiceProvider.GetRequiredService<IAuditRepository>());
    }

    [Fact]
    public async Task Migrate_BesideTheAppsTables_KeepsItsOwnHistoryTable()
    {
        var connectionString = ConnectionTo(NewDatabaseName());
        await using (var app = new HostDbContext(new DbContextOptionsBuilder<HostDbContext>().UseNpgsql(connectionString).Options))
            await app.Database.MigrateAsync();

        await using var _ = await AuditOnAsync(connectionString);

        var tables = await TablesAsync(connectionString);
        tables.Should().Contain(["AuditEntries", AuditDbContext.MigrationsHistoryTable, "__EFMigrationsHistory", "TestItems"]);
        await using var audit = new AuditDbContext(AuditPostgresServiceCollectionExtensions.Options(connectionString));
        // Its own history holds its own migrations, and none of the app's
        (await audit.Database.GetAppliedMigrationsAsync()).Should().Equal(audit.Database.GetMigrations())
            .And.Contain(m => m.EndsWith("_AuditInitial", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Migrate_OnADatabaseOfItsOwn_LeavesTheAppsDatabaseAlone()
    {
        var appDatabase = ConnectionTo(NewDatabaseName());
        var auditDatabase = ConnectionTo(NewDatabaseName());
        await using (var app = new HostDbContext(new DbContextOptionsBuilder<HostDbContext>().UseNpgsql(appDatabase).Options))
            await app.Database.MigrateAsync();

        await using var _ = await AuditOnAsync(auditDatabase);

        (await TablesAsync(auditDatabase)).Should().Contain("AuditEntries").And.NotContain("TestItems");
        (await TablesAsync(appDatabase)).Should().NotContain("AuditEntries");
    }

    [Fact]
    public async Task Add_TheSameEventTwice_WritesOneEntry_WithItsValues()
    {
        await using var provider = await AuditOnAsync(ConnectionTo(NewDatabaseName()));
        var entry = Entry(Guid.NewGuid(), 1);

        var first = await WithRepositoryAsync(provider, r => r.AddAsync(entry));
        var again = await WithRepositoryAsync(provider, r => r.AddAsync(entry with { Action = "something else" }));
        var history = await WithRepositoryAsync(provider, r => r.HistoryAsync("Issue", "r1", new FilterParams()));

        first.Should().BeTrue();
        again.Should().BeFalse("a redelivered event adds nothing");
        history.Items.Should().ContainSingle();
        var stored = history.Items[0];
        stored.Id.Should().NotBe(Guid.Empty);
        stored.Action.Should().Be(AuditActions.Updated);
        stored.UserName.Should().Be("Dana");
        stored.OccurredAt.Should().Be(T0.AddMinutes(1));
        stored.Values!.Value[0].GetProperty("newValue").GetInt32().Should().Be(4);
    }

    [Fact]
    public async Task History_IsOneRecordsEntries_OldestFirst()
    {
        await using var provider = await AuditOnAsync(ConnectionTo(NewDatabaseName()));
        var tenant = Guid.NewGuid();
        // Written out of order (a retried delivery arrives late): read in the order they happened
        await WithRepositoryAsync(provider, r => r.AddAsync(Entry(tenant, 3)));
        await WithRepositoryAsync(provider, r => r.AddAsync(Entry(tenant, 1, AuditActions.Created)));
        await WithRepositoryAsync(provider, r => r.AddAsync(Entry(tenant, 2, recordId: "other")));

        var history = await WithRepositoryAsync(provider, r => r.HistoryAsync("Issue", "r1", new FilterParams()));

        history.Items.Select(e => e.Action).Should().Equal(AuditActions.Created, AuditActions.Updated);
        history.TotalRecords.Should().Be(2);
    }

    [Fact]
    public async Task List_IsNewestFirst_FilteredAndByOrganization()
    {
        await using var provider = await AuditOnAsync(ConnectionTo(NewDatabaseName()));
        var tenant = Guid.NewGuid();
        await WithRepositoryAsync(provider, r => r.AddAsync(Entry(tenant, 1, AuditActions.Created, "WEB-1")));
        await WithRepositoryAsync(provider, r => r.AddAsync(Entry(tenant, 2, AuditActions.Updated, "WEB-1")));
        await WithRepositoryAsync(provider, r => r.AddAsync(Entry(tenant, 3, "project.key-changed", "WEB")));
        await WithRepositoryAsync(provider, r => r.AddAsync(Entry(Guid.NewGuid(), 4, AuditActions.Created, "API-1")));
        await WithRepositoryAsync(provider, r => r.AddAsync(Entry(null, 5, AuditActions.Created, "SYS")));

        var mine = await WithRepositoryAsync(provider, r => r.ListAsync(new FilterParams(), tenant));
        var all = await WithRepositoryAsync(provider, r => r.ListAsync(new FilterParams(), null));
        var updates = await WithRepositoryAsync(provider, r => r.ListAsync(new FilterParams { Filters = new() { ["action"] = AuditActions.Updated } }, tenant));
        var web = await WithRepositoryAsync(provider, r => r.ListAsync(new FilterParams { ContainsFilters = new() { ["recordLabel"] = "web-" }, SortBy = "occurredAt" }, tenant));

        mine.Items.Select(e => e.RecordLabel).Should().Equal("WEB", "WEB-1", "WEB-1");
        all.TotalRecords.Should().Be(5);
        updates.Items.Should().ContainSingle();
        web.Items.Select(e => e.Action).Should().Equal(AuditActions.Created, AuditActions.Updated);
    }

    [Fact]
    public async Task DeleteBefore_RemovesOnlyOlderEntries()
    {
        await using var provider = await AuditOnAsync(ConnectionTo(NewDatabaseName()));
        await WithRepositoryAsync(provider, r => r.AddAsync(Entry(null, 1)));
        await WithRepositoryAsync(provider, r => r.AddAsync(Entry(null, 10)));

        var deleted = await WithRepositoryAsync(provider, r => r.DeleteBeforeAsync(T0.AddMinutes(5)));
        var left = await WithRepositoryAsync(provider, r => r.ListAsync(new FilterParams(), null));

        deleted.Should().Be(1);
        left.Items.Should().ContainSingle().Which.OccurredAt.Should().Be(T0.AddMinutes(10));
    }
}
