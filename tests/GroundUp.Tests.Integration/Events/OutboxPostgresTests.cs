using FluentAssertions;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Data.Postgres;
using GroundUp.Data.Postgres.Outbox;
using GroundUp.Events;
using GroundUp.Events.Outbox;
using GroundUp.Tests.Host.Data;
using GroundUp.Tests.Host.TestItems;
using GroundUp.Tests.Integration.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace GroundUp.Tests.Integration.Events;

/// <summary>
/// GU-125 on a real Postgres: the outbox's tables (<c>HostOutboxEvents</c>, <c>HostOutboxDeliveries</c>), the change and
/// its event saved together or not at all, the worker's rounds (once per listener, two workers, retries, the limit,
/// the lease), the event's context reaching the listener, and the retention. The worker's loop is off; each test runs
/// its rounds and moves the clock itself.
/// </summary>
[Collection("Postgres")]
public sealed class OutboxPostgresTests
{
    private readonly PostgresFixture _fixture;
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));
    private readonly Probe _probe = new();

    public OutboxPostgresTests(PostgresFixture fixture)
    {
        _fixture = fixture;
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    /// <summary>A new database with the host's schema (its outbox included); returns its connection string.</summary>
    private string NewDatabase()
    {
        var connectionString = new Npgsql.NpgsqlConnectionStringBuilder(_fixture.ConnectionString) { Database = $"outbox_{Guid.NewGuid():N}" }.ConnectionString;
        using var context = new HostDbContext(new DbContextOptionsBuilder<HostDbContext>().UseNpgsql(connectionString).Options);
        context.Database.EnsureCreated();
        return connectionString;
    }

    private ServiceProvider Build(string connectionString, bool flaky = false)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<HostDbContext>(options => options.UseNpgsql(connectionString));
        services.AddSingleton<IUniqueConstraintDetector, PostgresUniqueConstraintDetector>();
        services.AddGroundUpOutboxStore<HostDbContext>(isDefault: true);
        services.AddGroundUpEvents(events => events.UseOutbox(o =>
        {
            o.RunInBackground = false;
            o.MaxAttempts = 3;
            o.BatchSize = 5;
            o.Lease = TimeSpan.FromMinutes(2);
            o.Retention = TimeSpan.FromDays(30);
        }));
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton(Substitute.For<IHostApplicationLifetime>());
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddSingleton(_probe);
        services.AddScoped<IEventHandler<EntityCreatedEvent<ItemNote>>, ImmediateListener>();
        services.AddScoped<IDurableEventHandler<EntityCreatedEvent<ItemNote>>, ProbeListener>();
        if (flaky)
            services.AddScoped<IDurableEventHandler<EntityCreatedEvent<ItemNote>>, FlakyListener>();
        return services.BuildServiceProvider();
    }

    private static EntityCreatedEvent<ItemNote> Note(string name = "Note") => new() { Entity = new ItemNote(Guid.NewGuid(), name) };

    private static TestItem Item(string name) => new() { Name = name, TenantId = Guid.NewGuid(), OccurredAt = DateTime.UtcNow };

    private static async Task PublishAsync(ServiceProvider provider, IEvent @event)
    {
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IEventBus>().PublishAsync((EntityCreatedEvent<ItemNote>)@event);
    }

    private static async Task<(List<OutboxEvent> Events, List<OutboxDelivery> Deliveries, int Items)> ReadAsync(ServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<HostDbContext>();
        return (
            await context.Set<OutboxEvent>().AsNoTracking().ToListAsync(),
            await context.Set<OutboxDelivery>().AsNoTracking().ToListAsync(),
            await context.TestItems.IgnoreQueryFilters().CountAsync());
    }

    private static Task<OutboxRound> RoundAsync(ServiceProvider provider)
        => provider.GetRequiredService<IOutboxDispatcher>().DeliverDueAsync();

    // ── writing ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Transaction_ThatSucceeds_SavesTheChangeAndTheEventTogether_AndRunsImmediateListenersAfterTheCommit()
    {
        await using var provider = Build(NewDatabase());
        var note = Note();

        await using (var scope = provider.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var context = services.GetRequiredService<HostDbContext>();
            var result = await services.GetRequiredService<DbContextUnitOfWork<HostDbContext>>().ExecuteInTransactionAsync(async ct =>
            {
                context.TestItems.Add(Item("Saved"));
                await context.SaveChangesAsync(ct);
                await services.GetRequiredService<IEventBus>().PublishAsync(note, ct);
                _probe.ImmediateBeforeCommit = _probe.Immediate.Count;
                return OperationResult<bool>.Ok(true);
            });
            result.Success.Should().BeTrue();
        }

        var (events, deliveries, items) = await ReadAsync(provider);
        items.Should().Be(1);
        events.Should().ContainSingle().Which.Id.Should().Be(note.EventId);
        events[0].Status.Should().Be(OutboxEventStatus.Waiting);
        events[0].RecordType.Should().Be("ItemNote");
        deliveries.Should().ContainSingle().Which.Listener.Should().EndWith("+ProbeListener");
        _probe.ImmediateBeforeCommit.Should().Be(0, "immediate listeners wait for the commit");
        _probe.Immediate.Should().ContainSingle().Which.Should().BeTrue("the listener saw the committed change");
    }

    [Fact]
    public async Task Transaction_ThatReturnsAFailure_LeavesNeitherTheChangeNorTheEvent()
    {
        await using var provider = Build(NewDatabase());

        await using (var scope = provider.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var context = services.GetRequiredService<HostDbContext>();
            var result = await services.GetRequiredService<DbContextUnitOfWork<HostDbContext>>().ExecuteInTransactionAsync(async ct =>
            {
                context.TestItems.Add(Item("Rolled back"));
                await context.SaveChangesAsync(ct);
                await services.GetRequiredService<IEventBus>().PublishAsync(Note(), ct);
                return OperationResult<bool>.Fail("No", 400);
            });
            result.StatusCode.Should().Be(400);
        }

        var (events, deliveries, items) = await ReadAsync(provider);
        items.Should().Be(0);
        events.Should().BeEmpty();
        deliveries.Should().BeEmpty();
        _probe.Immediate.Should().BeEmpty("a rollback never runs the immediate listeners");
    }

    [Fact]
    public async Task Transaction_ThatThrows_LeavesNeitherTheChangeNorTheEvent()
    {
        await using var provider = Build(NewDatabase());

        await using (var scope = provider.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var context = services.GetRequiredService<HostDbContext>();
            var run = () => services.GetRequiredService<DbContextUnitOfWork<HostDbContext>>().ExecuteInTransactionAsync(async ct =>
            {
                context.TestItems.Add(Item("Rolled back"));
                await context.SaveChangesAsync(ct);
                await services.GetRequiredService<IEventBus>().PublishAsync(Note(), ct);
                throw new InvalidOperationException("after the publish");
            });
            await run.Should().ThrowAsync<InvalidOperationException>();
        }

        var (events, _, items) = await ReadAsync(provider);
        items.Should().Be(0);
        events.Should().BeEmpty();
    }

    [Fact]
    public async Task Publish_OutsideATransaction_SavesTheEvent_AndNothingElseTheContextTracks()
    {
        await using var provider = Build(NewDatabase());

        await using (var scope = provider.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            services.GetRequiredService<HostDbContext>().TestItems.Add(Item("Not saved"));
            await services.GetRequiredService<IEventBus>().PublishAsync(Note());
        }

        var (events, deliveries, items) = await ReadAsync(provider);
        events.Should().ContainSingle();
        deliveries.Should().ContainSingle();
        items.Should().Be(0, "storing an event never saves the service's pending changes");
    }

    // ── delivering ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Deliver_AnEventStoredWhileTheWorkerWasStopped_IsDeliveredOnce()
    {
        await using var provider = Build(NewDatabase());
        var note = Note("Waiting");
        await PublishAsync(provider, note);

        var first = await RoundAsync(provider);
        var second = await RoundAsync(provider);

        first.Delivered.Should().Be(1);
        second.Taken.Should().Be(0);
        _probe.Durable.Should().ContainSingle().Which.Should().Be(note.EventId);
        var (events, deliveries, _) = await ReadAsync(provider);
        events.Single().Status.Should().Be(OutboxEventStatus.Delivered);
        events.Single().CompletedAt.Should().Be(_time.GetUtcNow().UtcDateTime);
        deliveries.Single().Status.Should().Be(OutboxDeliveryStatus.Delivered);
        deliveries.Single().LockedUntil.Should().BeNull();
    }

    [Fact]
    public async Task Deliver_TwoWorkersAtOnce_DeliverEachEventOnce()
    {
        var database = NewDatabase();
        await using var one = Build(database);
        await using var two = Build(database);
        var published = new List<Guid>();
        for (var i = 0; i < 30; i++)
        {
            var note = Note($"Note {i}");
            published.Add(note.EventId);
            await PublishAsync(one, note);
        }

        async Task DrainAsync(ServiceProvider provider)
        {
            while ((await RoundAsync(provider)).Taken > 0)
            {
            }
        }
        await Task.WhenAll(DrainAsync(one), DrainAsync(two));

        _probe.Durable.Should().HaveCount(30).And.OnlyHaveUniqueItems().And.BeEquivalentTo(published);
        var (events, _, _) = await ReadAsync(one);
        events.Should().OnlyContain(e => e.Status == OutboxEventStatus.Delivered);
    }

    [Fact]
    public async Task Deliver_AFailingListener_IsRetriedAfterItsWait_FailedAtTheLimit_AndTheOtherIsNotCalledAgain()
    {
        await using var provider = Build(NewDatabase(), flaky: true);
        await PublishAsync(provider, Note());

        var first = await RoundAsync(provider);
        var tooSoon = await RoundAsync(provider);
        _time.Advance(TimeSpan.FromSeconds(7));
        var second = await RoundAsync(provider);
        _time.Advance(TimeSpan.FromSeconds(13));
        var third = await RoundAsync(provider);

        first.Should().Be(new OutboxRound(1, 1, 0, 0));
        tooSoon.Taken.Should().Be(0, "the retry waits about 5 seconds");
        second.Should().Be(new OutboxRound(0, 1, 0, 0));
        third.Should().Be(new OutboxRound(0, 0, 1, 0));
        _probe.Durable.Should().ContainSingle("the listener that succeeded is not called again");
        _probe.FlakyAttempts.Should().Be(3);
        var (events, deliveries, _) = await ReadAsync(provider);
        events.Single().Status.Should().Be(OutboxEventStatus.Failed);
        var failed = deliveries.Single(d => d.Listener.EndsWith("+FlakyListener"));
        failed.Status.Should().Be(OutboxDeliveryStatus.Failed);
        failed.Attempts.Should().Be(3);
        failed.LastError.Should().Be("System.InvalidOperationException: Flaky on purpose");
        deliveries.Single(d => d.Listener.EndsWith("+ProbeListener")).Status.Should().Be(OutboxDeliveryStatus.Delivered);
    }

    [Fact]
    public async Task Deliver_ADeliveryTakenByAWorkerThatStopped_IsTakenAgainOnlyAfterItsLease()
    {
        await using var provider = Build(NewDatabase());
        await PublishAsync(provider, Note());
        await using (var scope = provider.CreateAsyncScope())
        {
            // A worker took it and stopped before recording anything
            var now = _time.GetUtcNow().UtcDateTime;
            (await scope.ServiceProvider.GetRequiredService<IOutboxStore>().ClaimAsync(5, now, now.AddMinutes(2))).Should().ContainSingle();
        }

        var locked = await RoundAsync(provider);
        _time.Advance(TimeSpan.FromMinutes(3));
        var afterTheLease = await RoundAsync(provider);

        locked.Taken.Should().Be(0);
        afterTheLease.Delivered.Should().Be(1);
    }

    [Fact]
    public async Task Deliver_GivesTheListenerTheEventsTenantUserAndCorrelation()
    {
        await using var provider = Build(NewDatabase());
        var tenant = Guid.NewGuid();
        var user = Guid.NewGuid();
        await using (var scope = provider.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<TenantContext>().TenantId = tenant;
            using (CorrelationContext.Begin("corr-outbox"))
            using (AmbientIdentity.Begin(user))
                await scope.ServiceProvider.GetRequiredService<IEventBus>().PublishAsync(Note());
        }

        await RoundAsync(provider);

        _probe.Context.Should().Be((tenant, user, "corr-outbox"));
        var (events, _, _) = await ReadAsync(provider);
        events.Single().TenantId.Should().Be(tenant);
        events.Single().UserId.Should().Be(user);
        events.Single().CorrelationId.Should().Be("corr-outbox");
    }

    // ── reading and retrying (the Events page) ───────────────────────────────

    [Fact]
    public async Task List_FiltersSortsAndCounts_OneOrganizationsEvents()
    {
        await using var provider = Build(NewDatabase());
        var tenant = Guid.NewGuid();
        await using (var scope = provider.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IOutboxStore>();
            var now = _time.GetUtcNow().UtcDateTime;
            OutboxEventRecord Record(Guid? t, int minutes, string label) =>
                new(Guid.NewGuid(), "Some.Event", t, null, "corr", null, now.AddMinutes(minutes), "Issue", null, label, "{}", $"Name {label}");
            await store.WriteAsync(Record(tenant, 1, "WEB-1"), ["L"], now);
            await store.WriteAsync(Record(tenant, 2, "WEB-2"), [], now);
            await store.WriteAsync(Record(tenant, 3, "API-1"), [], now);
            await store.WriteAsync(Record(Guid.NewGuid(), 4, "WEB-3"), [], now);
            await store.WriteAsync(Record(null, 5, "SYS"), [], now);
        }

        await using var read = provider.CreateAsyncScope();
        var outbox = read.ServiceProvider.GetRequiredService<IOutboxStore>();
        var (newest, all) = await outbox.ListAsync(new GroundUp.Core.Models.FilterParams(), tenant, 2);
        var (web, webCount) = await outbox.ListAsync(new GroundUp.Core.Models.FilterParams
        {
            ContainsFilters = new() { ["recordLabel"] = "web" },
            SortBy = "occurredAt",
        }, tenant, 10);
        var (waiting, _) = await outbox.ListAsync(new GroundUp.Core.Models.FilterParams { Filters = new() { ["status"] = "0" } }, null, 10);

        newest.Select(e => e.RecordLabel).Should().Equal("API-1", "WEB-2");
        all.Should().Be(3, "the other organization's and the system's are left out");
        web.Select(e => e.RecordLabel).Should().Equal("WEB-1", "WEB-2");
        webCount.Should().Be(2);
        newest[0].Module.Should().Be("Host");
        newest[0].UserName.Should().Be("Name API-1", "GU-39: the name is stored with the event");
        waiting.Should().ContainSingle().Which.Listeners.Should().Be(1);
    }

    [Fact]
    public async Task RetryAndDismiss_ChangeOnlyAFailedDelivery_AndTheEventsStatus()
    {
        await using var provider = Build(NewDatabase(), flaky: true);
        var note = Note();
        await PublishAsync(provider, note);
        for (var i = 0; i < 3; i++)
        {
            await RoundAsync(provider);
            _time.Advance(TimeSpan.FromMinutes(1));
        }
        await using var scope = provider.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IOutboxStore>();
        var detail = (await store.GetAsync(note.EventId))!;
        var failed = detail.Deliveries.Single(d => d.Status == OutboxDeliveryStatus.Failed);
        var delivered = detail.Deliveries.Single(d => d.Status == OutboxDeliveryStatus.Delivered);
        var now = _time.GetUtcNow().UtcDateTime;

        (await store.RetryAsync(note.EventId, delivered.Id, now)).Should().BeFalse("only a failed delivery");
        (await store.RetryAsync(note.EventId, failed.Id, now)).Should().BeTrue();
        var retried = (await store.GetAsync(note.EventId))!;
        for (var i = 0; i < 3; i++)
        {
            await RoundAsync(provider);
            _time.Advance(TimeSpan.FromMinutes(1));
        }
        (await store.DismissAsync(note.EventId, failed.Id, _time.GetUtcNow().UtcDateTime)).Should().BeTrue();
        var dismissed = (await store.GetAsync(note.EventId))!;

        detail.Content.GetProperty("entity").GetProperty("name").GetString().Should().Be("Note");
        retried.Event.Status.Should().Be(OutboxEventStatus.Waiting);
        retried.Deliveries.Single(d => d.Id == failed.Id).Attempts.Should().Be(0);
        _probe.FlakyAttempts.Should().Be(6, "three before the retry, three after");
        dismissed.Event.Status.Should().Be(OutboxEventStatus.Delivered);
        dismissed.Deliveries.Single(d => d.Id == failed.Id).Status.Should().Be(OutboxDeliveryStatus.Dismissed);
        _probe.Durable.Should().ContainSingle("the delivered listener is never called again");
    }

    // ── retention ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Retention_DeletesDeliveredEventsOlderThanIt_AndKeepsFailedOnes()
    {
        await using var provider = Build(NewDatabase(), flaky: true);
        await PublishAsync(provider, Note("Fails"));
        await RoundAsync(provider);
        _time.Advance(TimeSpan.FromMinutes(1));
        await RoundAsync(provider);
        _time.Advance(TimeSpan.FromMinutes(1));
        await RoundAsync(provider);
        await using (var scope = provider.CreateAsyncScope())
        {
            // Delivered at once: an event with no listener (stored directly in the outbox)
            await scope.ServiceProvider.GetRequiredService<IOutboxStore>().WriteAsync(
                new OutboxEventRecord(Guid.NewGuid(), "Some.Event", null, null, null, null, _time.GetUtcNow().UtcDateTime, null, null, null, "{}"),
                [], _time.GetUtcNow().UtcDateTime);
        }
        var dispatcher = provider.GetRequiredService<IOutboxDispatcher>();

        var tooYoung = await dispatcher.DeleteExpiredAsync();
        _time.Advance(TimeSpan.FromDays(31));
        var old = await dispatcher.DeleteExpiredAsync();

        tooYoung.Should().Be(0);
        old.Should().Be(1);
        var (events, deliveries, _) = await ReadAsync(provider);
        events.Should().ContainSingle().Which.Status.Should().Be(OutboxEventStatus.Failed);
        deliveries.Should().HaveCount(2).And.OnlyContain(d => d.EventId == events[0].Id);
    }

    // ── the test's types ─────────────────────────────────────────────────────

    /// <summary>The record the tests' events are about.</summary>
    public sealed record ItemNote(Guid Id, string Name);

    /// <summary>What the listeners saw.</summary>
    public sealed class Probe
    {
        private readonly object _gate = new();

        public List<bool> Immediate { get; } = [];

        public int ImmediateBeforeCommit { get; set; } = -1;

        public List<Guid> Durable { get; } = [];

        public int FlakyAttempts { get; set; }

        public (Guid Tenant, Guid? User, string? Correlation) Context { get; set; }

        public void Delivered(Guid eventId)
        {
            lock (_gate)
                Durable.Add(eventId);
        }
    }

    /// <summary>An immediate listener: notes whether the change is visible from outside the transaction.</summary>
    public sealed class ImmediateListener(Probe probe, IServiceScopeFactory scopes) : IEventHandler<EntityCreatedEvent<ItemNote>>
    {
        public async Task HandleAsync(EntityCreatedEvent<ItemNote> @event, CancellationToken cancellationToken = default)
        {
            await using var scope = scopes.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<HostDbContext>();
            probe.Immediate.Add(await context.TestItems.IgnoreQueryFilters().AnyAsync(cancellationToken));
        }
    }

    /// <summary>A durable listener that succeeds and notes the context it ran in.</summary>
    public sealed class ProbeListener(Probe probe, ITenantContext tenant) : IDurableEventHandler<EntityCreatedEvent<ItemNote>>
    {
        public async Task HandleAsync(EntityCreatedEvent<ItemNote> @event, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            probe.Context = (tenant.TenantId, AmbientIdentity.UserId, new CorrelationContext().CorrelationId);
            probe.Delivered(@event.EventId);
        }
    }

    /// <summary>A durable listener that always fails.</summary>
    public sealed class FlakyListener(Probe probe) : IDurableEventHandler<EntityCreatedEvent<ItemNote>>
    {
        public Task HandleAsync(EntityCreatedEvent<ItemNote> @event, CancellationToken cancellationToken = default)
        {
            probe.FlakyAttempts++;
            throw new InvalidOperationException("Flaky on purpose");
        }
    }
}
