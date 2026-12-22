using FluentAssertions;
using GroundUp.Audit;
using GroundUp.Audit.Core;
using GroundUp.Audit.Data.Postgres;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Constants;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Data.Postgres;
using GroundUp.Data.Postgres.Outbox;
using GroundUp.Events;
using GroundUp.Events.Outbox;
using GroundUp.Tests.Host.Data;
using GroundUp.Tests.Integration.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace GroundUp.Tests.Integration.Audit;

/// <summary>
/// GU-39 end to end on Postgres: an audited change saved with its event, delivered by the outbox, written once with the
/// user's name; a manual entry rolled back with its change; and what <c>audit.read</c> lets the caller list.
/// </summary>
[Collection("Postgres")]
public sealed class AuditThroughOutboxTests
{
    private readonly PostgresFixture _fixture;
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _user = Guid.NewGuid();
    private readonly IScopeWideAuthorizer _authorizer = Substitute.For<IScopeWideAuthorizer>();

    public AuditThroughOutboxTests(PostgresFixture fixture)
    {
        _fixture = fixture;
        _authorizer.AccessAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(ScopeWideAccess.Everything);
    }

    /// <summary>A note about a record, as an app's DTO.</summary>
    public sealed record NoteDto(Guid Id, string Title, int Priority);

    private async Task<ServiceProvider> BuildAsync()
    {
        var connectionString = new Npgsql.NpgsqlConnectionStringBuilder(_fixture.ConnectionString) { Database = $"auditoutbox_{Guid.NewGuid():N}" }.ConnectionString;
        await using (var app = new HostDbContext(new DbContextOptionsBuilder<HostDbContext>().UseNpgsql(connectionString).Options))
            await app.Database.MigrateAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<HostDbContext>(options => options.UseNpgsql(connectionString));
        services.AddSingleton<IUniqueConstraintDetector, PostgresUniqueConstraintDetector>();
        services.AddGroundUpOutboxStore<HostDbContext>(isDefault: true);
        services.AddGroundUpEvents(events => events.UseOutbox(o => o.RunInBackground = false));
        services.AddSingleton(Substitute.For<IHostApplicationLifetime>());
        var user = Substitute.For<ICurrentUser>();
        user.UserId.Returns(_user);
        user.DisplayName.Returns("Dana Admin");
        services.AddSingleton(user);
        services.AddScoped<TenantContext>(_ => new TenantContext { TenantId = _tenant });
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddSingleton(_authorizer);
        services.AddGroundUpAudit(audit => audit.Record<NoteDto>());
        services.AddGroundUpAuditPostgres(connectionString);
        var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        foreach (var migrator in scope.ServiceProvider.GetServices<IDatabaseMigrator>())
            await migrator.MigrateAsync();
        return provider;
    }

    private static async Task DrainAsync(ServiceProvider provider)
    {
        var dispatcher = provider.GetRequiredService<IOutboxDispatcher>();
        while ((await dispatcher.DeliverDueAsync()).Taken > 0)
        {
        }
    }

    private static async Task<PaginatedData<AuditEntryDto>> HistoryAsync(ServiceProvider provider, Guid id)
    {
        await using var scope = provider.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IAuditService>().HistoryAsync("Note", id.ToString(), new FilterParams())).Data!;
    }

    [Fact]
    public async Task AnAuditedChange_ThroughTheOutbox_IsOneEntry_WithTheUsersName_AndARedeliveryAddsNothing()
    {
        await using var provider = await BuildAsync();
        var before = new NoteDto(Guid.NewGuid(), "First", 1);
        var after = before with { Priority = 4 };
        var created = new EntityCreatedEvent<NoteDto> { Entity = before, RecordLabel = "N-1" };
        var updated = new EntityUpdatedEvent<NoteDto> { Entity = after, Changes = EntityChanges.Between(before, after), RecordLabel = "N-1" };
        await using (var scope = provider.CreateAsyncScope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<DbContextUnitOfWork<HostDbContext>>().ExecuteInTransactionAsync(async ct =>
            {
                await scope.ServiceProvider.GetRequiredService<IEventBus>().PublishAsync(created, ct);
                await scope.ServiceProvider.GetRequiredService<IEventBus>().PublishAsync(updated, ct);
                return OperationResult<bool>.Ok(true);
            });
            result.Success.Should().BeTrue();
        }

        (await HistoryAsync(provider, before.Id)).Items.Should().BeEmpty("entries are written by the worker");
        await DrainAsync(provider);
        await using (var scope = provider.CreateAsyncScope())
        {
            // Delivered again (the app stopped before the success was recorded): nothing more is written
            var listener = new RecordAuditListener<NoteDto>(scope.ServiceProvider.GetRequiredService<IAuditRepository>(), new EventDeliveryContext());
            await listener.HandleAsync(updated);
        }
        var history = await HistoryAsync(provider, before.Id);

        history.Items.Select(e => e.Action).Should().Equal(AuditActions.Created, AuditActions.Updated);
        history.Items.Should().OnlyContain(e => e.UserId == _user && e.UserName == "Dana Admin" && e.TenantId == _tenant && e.RecordLabel == "N-1");
        history.Items[1].Values!.Value.EnumerateArray().Select(c => c.GetProperty("field").GetString()).Should().Equal("priority");
    }

    [Fact]
    public async Task AManualEntry_InATransactionThatRollsBack_IsNeverWritten_AndOneThatCommits_Is()
    {
        await using var provider = await BuildAsync();
        var record = new AuditRecord("Note", Guid.NewGuid().ToString(), "N-2");
        await using (var scope = provider.CreateAsyncScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<DbContextUnitOfWork<HostDbContext>>();
            var audit = scope.ServiceProvider.GetRequiredService<IAuditService>();
            await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await audit.LogAsync("note.key-changed", record, "changed the key from A to B", null, ct);
                return OperationResult<bool>.Fail("No", 400);
            });
            await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await audit.LogAsync("note.key-changed", record, "changed the key from A to C", new { from = "A", to = "C" }, ct);
                return OperationResult<bool>.Ok(true);
            });
        }

        await DrainAsync(provider);
        var history = await HistoryAsync(provider, Guid.Parse(record.Id!));

        var entry = history.Items.Should().ContainSingle().Subject;
        entry.Description.Should().Be("changed the key from A to C");
        entry.UserName.Should().Be("Dana Admin");
        entry.Values!.Value.GetProperty("to").GetString().Should().Be("C");
    }

    [Fact]
    public async Task List_ShowsWhatAuditReadAllows()
    {
        await using var provider = await BuildAsync();
        await using (var scope = provider.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IEventBus>().PublishAsync(new EntityCreatedEvent<NoteDto> { Entity = new NoteDto(Guid.NewGuid(), "Mine", 1) });
        await using (var scope = provider.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IEventBus>().PublishAsync(new EntityCreatedEvent<NoteDto> { Entity = new NoteDto(Guid.NewGuid(), "Theirs", 1), TenantId = Guid.NewGuid() });
        await DrainAsync(provider);
        _authorizer.AccessAsync(AuditPermissionKeys.Read, Arg.Any<CancellationToken>())
            .Returns(ScopeWideAccess.Everything, ScopeWideAccess.Of(_tenant), ScopeWideAccess.None);

        async Task<int> CountAsync()
        {
            await using var scope = provider.CreateAsyncScope();
            return (await scope.ServiceProvider.GetRequiredService<IAuditService>().ListAsync(new FilterParams())).Data!.TotalRecords;
        }

        (await CountAsync()).Should().Be(2, "the system sees every entry");
        (await CountAsync()).Should().Be(1, "an organization sees its own");
        (await CountAsync()).Should().Be(0, "without audit.read, none");
    }
}
