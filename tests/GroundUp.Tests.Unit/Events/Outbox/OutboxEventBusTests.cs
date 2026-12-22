using System.Text.Json;
using FluentAssertions;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Events;
using GroundUp.Events.Outbox;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace GroundUp.Tests.Unit.Events.Outbox;

/// <summary>
/// <see cref="OutboxEventBus"/> (GU-125): which events are stored, the row and its deliveries, inside a transaction (in
/// it, immediate listeners after the commit) and outside one (the app's outbox, then the listeners).
/// </summary>
public sealed class OutboxEventBusTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private readonly IOutboxStore _store = Substitute.For<IOutboxStore>();
    private readonly IEventHandler<EntityCreatedEvent<WidgetDto>> _immediate = Substitute.For<IEventHandler<EntityCreatedEvent<WidgetDto>>>();
    private readonly IEventHandler<WidgetShipped> _shippedImmediate = Substitute.For<IEventHandler<WidgetShipped>>();
    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();

    public OutboxEventBusTests()
    {
        _store.IsDefault.Returns(true);
        _store.Module.Returns("Test");
    }

    private (OutboxEventBus Bus, ServiceProvider Provider) Create(bool durable = true, Action<OutboxOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddGroundUpEvents(events => events.UseOutbox(configure));
        services.AddSingleton<TimeProvider>(new ManualTime(Now));
        services.AddScoped(_ => _store);
        services.AddSingleton(_immediate);
        services.AddSingleton(_shippedImmediate);
        if (durable)
        {
            services.AddScoped<IDurableEventHandler<EntityCreatedEvent<WidgetDto>>, RecordingDurableListener>();
            services.AddScoped<IDurableEventHandler<EntityCreatedEvent<WidgetDto>>, OtherDurableListener>();
        }
        var tenant = Substitute.For<ITenantContext>();
        tenant.TenantId.Returns(_tenantId);
        services.AddSingleton(tenant);
        var user = Substitute.For<ICurrentUser>();
        user.UserId.Returns(_userId);
        user.DisplayName.Returns("Dana Admin");
        services.AddSingleton(user);
        var provider = services.BuildServiceProvider();
        var scope = provider.CreateScope();
        return ((OutboxEventBus)scope.ServiceProvider.GetRequiredService<IEventBus>(), provider);
    }

    private static EntityCreatedEvent<WidgetDto> Created() => new() { Entity = new WidgetDto(Guid.NewGuid(), "Sprocket"), RecordLabel = "W-1" };

    [Fact]
    public async Task Publish_WithDurableListeners_OutsideATransaction_StoresTheRowWithADeliveryEach_ThenRunsTheImmediateListeners()
    {
        var (bus, _) = Create();
        var created = Created();
        var order = new List<string>();
        _store.WriteAsync(default!, default!, default, default).ReturnsForAnyArgs(_ => { order.Add("write"); return Task.CompletedTask; });
        _immediate.HandleAsync(default!, default).ReturnsForAnyArgs(_ => { order.Add("immediate"); return Task.CompletedTask; });

        await bus.PublishAsync(created);

        order.Should().Equal("write", "immediate");
        await _store.Received(1).WriteAsync(
            Arg.Is<OutboxEventRecord>(r =>
                r.EventId == created.EventId
                && r.Type == "GroundUp.Events.EntityCreatedEvent<GroundUp.Tests.Unit.Events.Outbox.WidgetDto>"
                && r.TenantId == _tenantId && r.UserId == _userId
                && r.RecordType == "Widget" && r.RecordId == created.Entity.Id.ToString() && r.RecordLabel == "W-1"),
            Arg.Is<IReadOnlyList<string>>(l => l.SequenceEqual(new[]
            {
                "GroundUp.Tests.Unit.Events.Outbox.RecordingDurableListener",
                "GroundUp.Tests.Unit.Events.Outbox.OtherDurableListener",
            })),
            Now.UtcDateTime,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Publish_StoresTheContentAsCamelCaseJson_ThatReadsBackAsTheEvent()
    {
        var (bus, _) = Create();
        var created = Created();
        string? content = null;
        _store.WriteAsync(Arg.Do<OutboxEventRecord>(r => content = r.Content), Arg.Any<IReadOnlyList<string>>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        await bus.PublishAsync(created);

        content.Should().Contain("\"entity\":{").And.Contain("\"recordLabel\":\"W-1\"").And.NotContain("recordType");
        JsonSerializer.Deserialize<EntityCreatedEvent<WidgetDto>>(content!, EventJson.Options).Should().Be(created);
    }

    [Fact]
    public async Task Publish_StoresTheSignedInUsersName_ButNotForAnotherUser()
    {
        // GU-39: the name as it was at the change, never guessed for someone else
        var (bus, _) = Create();

        await bus.PublishAsync(Created());
        await bus.PublishAsync(Created() with { UserId = Guid.NewGuid() });

        await _store.Received(1).WriteAsync(Arg.Is<OutboxEventRecord>(r => r.UserId == _userId && r.UserName == "Dana Admin"),
            Arg.Any<IReadOnlyList<string>>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
        await _store.Received(1).WriteAsync(Arg.Is<OutboxEventRecord>(r => r.UserId != _userId && r.UserName == null),
            Arg.Any<IReadOnlyList<string>>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Publish_TheImmediateListenersSeeTheEventsDelivery()
    {
        var (bus, _) = Create();
        EventDeliveryInfo? seen = null;
        _immediate.HandleAsync(default!, default).ReturnsForAnyArgs(_ => { seen = EventDelivery.Current; return Task.CompletedTask; });
        var created = Created();

        await bus.PublishAsync(created);

        seen.Should().NotBeNull();
        seen!.EventId.Should().Be(created.EventId);
        seen.UserName.Should().Be("Dana Admin");
        seen.TenantId.Should().Be(_tenantId);
        EventDelivery.Current.Should().BeNull();
    }

    [Fact]
    public async Task Publish_TheEventsOwnTenantAndUser_WinOverTheRequests()
    {
        var (bus, _) = Create();
        var tenant = Guid.NewGuid();
        var user = Guid.NewGuid();

        await bus.PublishAsync(Created() with { TenantId = tenant, UserId = user });

        await _store.Received(1).WriteAsync(Arg.Is<OutboxEventRecord>(r => r.TenantId == tenant && r.UserId == user),
            Arg.Any<IReadOnlyList<string>>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Publish_InsideATransaction_WritesToItsOutbox_AndRunsTheImmediateListenersOnlyAfterTheCommit()
    {
        var (bus, _) = Create();
        var transactionStore = Substitute.For<IOutboxStore>();
        var created = Created();

        using (var scope = OutboxScope.Begin(transactionStore))
        {
            await bus.PublishAsync(created);

            await transactionStore.Received(1).WriteAsync(Arg.Any<OutboxEventRecord>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
            await _store.DidNotReceiveWithAnyArgs().WriteAsync(default!, default!, default, default);
            await _immediate.DidNotReceiveWithAnyArgs().HandleAsync(default!, default);

            await scope.CompleteAsync();
        }

        await _immediate.Received(1).HandleAsync(created, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Publish_InsideATransactionThatRollsBack_NeverRunsTheImmediateListeners()
    {
        var (bus, _) = Create();
        using (OutboxScope.Begin(Substitute.For<IOutboxStore>()))
        {
            await bus.PublishAsync(Created());
        }

        await _immediate.DidNotReceiveWithAnyArgs().HandleAsync(default!, default);
    }

    [Fact]
    public async Task Publish_InsideATransaction_AFailedWriteIsThrown_SoTheChangeRollsBack()
    {
        var (bus, _) = Create();
        var transactionStore = Substitute.For<IOutboxStore>();
        transactionStore.WriteAsync(default!, default!, default, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("db down"));

        using var scope = OutboxScope.Begin(transactionStore);
        var publish = () => bus.PublishAsync(Created());

        await publish.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Publish_OutsideATransaction_AFailedWriteIsLogged_AndTheImmediateListenersStillRun()
    {
        var (bus, _) = Create();
        _store.WriteAsync(default!, default!, default, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("db down"));
        var created = Created();

        await bus.PublishAsync(created);

        await _immediate.Received(1).HandleAsync(created, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Publish_WithNoDurableListener_ByDefault_IsNotStored_AndRunsAsToday()
    {
        var (bus, _) = Create(durable: false);
        var created = Created();

        await bus.PublishAsync(created);

        await _store.DidNotReceiveWithAnyArgs().WriteAsync(default!, default!, default, default);
        await _immediate.Received(1).HandleAsync(created, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Publish_StoringEveryEvent_StoresOneWithoutListeners_WithNoDeliveries()
    {
        var (bus, _) = Create(durable: false, configure: o => o.Store = OutboxStoring.All);

        await bus.PublishAsync(new WidgetShipped { Carrier = "Post" });

        await _store.Received(1).WriteAsync(Arg.Is<OutboxEventRecord>(r => r.RecordType == null),
            Arg.Is<IReadOnlyList<string>>(l => l.Count == 0), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Publish_StoringEveryEvent_LeavesASkippedTypeOut_ButNeverOneWithADurableListener()
    {
        var (bus, _) = Create(configure: o =>
        {
            o.Store = OutboxStoring.All;
            o.Skip<WidgetShipped>().Skip<EntityCreatedEvent<WidgetDto>>();
        });

        await bus.PublishAsync(new WidgetShipped { Carrier = "Post" });
        await bus.PublishAsync(Created());

        await _store.Received(1).WriteAsync(Arg.Is<OutboxEventRecord>(r => r.Type.Contains("EntityCreatedEvent")),
            Arg.Any<IReadOnlyList<string>>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
        await _shippedImmediate.ReceivedWithAnyArgs(1).HandleAsync(default!, default);
    }

    [Fact]
    public async Task Publish_NeverCallsADurableListener_TheWorkerDoes()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddGroundUpEvents(events => events.UseOutbox());
        services.AddScoped(_ => _store);
        var listener = new RecordingDurableListener();
        services.AddSingleton<IDurableEventHandler<EntityCreatedEvent<WidgetDto>>>(listener);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        await scope.ServiceProvider.GetRequiredService<IEventBus>().PublishAsync(Created());

        listener.Received.Should().BeEmpty();
    }

    [Fact]
    public async Task Publish_InBackgroundWork_TakesTheAmbientUser()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddGroundUpEvents(events => events.UseOutbox(o => o.Store = OutboxStoring.All));
        services.AddScoped(_ => _store);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var user = Guid.NewGuid();

        using (AmbientIdentity.Begin(user))
            await scope.ServiceProvider.GetRequiredService<IEventBus>().PublishAsync(new WidgetShipped { Carrier = "Post" });

        await _store.Received(1).WriteAsync(Arg.Is<OutboxEventRecord>(r => r.UserId == user && r.TenantId == null),
            Arg.Any<IReadOnlyList<string>>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }
}