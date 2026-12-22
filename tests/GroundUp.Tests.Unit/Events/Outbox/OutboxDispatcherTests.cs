using System.Text.Json;
using FluentAssertions;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Events;
using GroundUp.Events.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace GroundUp.Tests.Unit.Events.Outbox;

/// <summary>
/// <see cref="OutboxDispatcher"/> (GU-125) with a substitute outbox: a round takes the due deliveries, calls the named
/// listener with the event's context, and records Delivered, a retry, Failed at the limit, or Released when stopping.
/// </summary>
public sealed class OutboxDispatcherTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private const string CreatedType = "GroundUp.Events.EntityCreatedEvent<GroundUp.Tests.Unit.Events.Outbox.WidgetDto>";
    private const string Recording = "GroundUp.Tests.Unit.Events.Outbox.RecordingDurableListener";
    private readonly IOutboxStore _store = Substitute.For<IOutboxStore>();
    private readonly RecordingDurableListener _listener = new();
    private readonly ManualTime _time = new(Now);
    private readonly List<IOutboxDeliveryFilter> _filters = [];
    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();
    private Guid _seenTenant;
    private Guid? _seenUser;
    private string? _seenCorrelation;
    private EventDeliveryInfo? _seenDelivery;

    public OutboxDispatcherTests()
    {
        _store.IsDefault.Returns(true);
        _store.Module.Returns("Test");
        _listener.Before = _ =>
        {
            _seenUser = AmbientIdentity.UserId;
            _seenCorrelation = new CorrelationContext().CorrelationId;
            _seenDelivery = new EventDeliveryContext().Current;
            return Task.CompletedTask;
        };
    }

    private (OutboxDispatcher Dispatcher, IOutboxControl Control) Create(int maxAttempts = 3)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddGroundUpEvents(events => events.UseOutbox(o =>
        {
            o.MaxAttempts = maxAttempts;
            o.BatchSize = 5;
            o.Lease = TimeSpan.FromMinutes(2);
            o.Retention = TimeSpan.FromDays(30);
            o.RunInBackground = false;
        }));
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton(Substitute.For<IHostApplicationLifetime>());
        services.AddScoped(_ => _store);
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddSingleton<IDurableEventHandler<EntityCreatedEvent<WidgetDto>>>(_listener);
        services.AddScoped<IDurableEventHandler<EntityCreatedEvent<WidgetDto>>, TenantProbe>();
        services.AddSingleton(this);
        foreach (var filter in _filters)
            services.AddSingleton(filter);
        var provider = services.BuildServiceProvider();
        return (provider.GetRequiredService<OutboxDispatcher>(), provider.GetRequiredService<IOutboxControl>());
    }

    private OutboxClaim Claim(EntityCreatedEvent<WidgetDto> created, int attempts = 0, string listener = Recording, string type = CreatedType)
        => new(Guid.NewGuid(), created.EventId, listener, attempts, type, _tenantId, _userId, "corr-1", null,
            JsonSerializer.Serialize(created, EventJson.Options), "Dana Admin", created.OccurredAt);

    private void GivenClaims(params OutboxClaim[] claims)
        => _store.ClaimAsync(default, default, default, default).ReturnsForAnyArgs(claims, Array.Empty<OutboxClaim>());

    private static EntityCreatedEvent<WidgetDto> Created() => new() { Entity = new WidgetDto(Guid.NewGuid(), "Sprocket") };

    [Fact]
    public async Task DeliverDue_ClaimsABatch_UntilNowPlusTheLease()
    {
        var (dispatcher, _) = Create();
        GivenClaims();

        await dispatcher.DeliverDueAsync();

        await _store.Received(1).ClaimAsync(5, Now.UtcDateTime, Now.UtcDateTime.AddMinutes(2), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeliverDue_CallsTheListener_WithTheEventsUserTenantAndCorrelation_AndRecordsDelivered()
    {
        var (dispatcher, _) = Create();
        var created = Created();
        var claim = Claim(created);
        GivenClaims(claim);

        var round = await dispatcher.DeliverDueAsync();

        round.Delivered.Should().Be(1);
        _listener.Received.Should().ContainSingle().Which.Should().Be(created);
        _seenUser.Should().Be(_userId);
        _seenCorrelation.Should().Be("corr-1");
        _seenDelivery.Should().Be(new EventDeliveryInfo(created.EventId, _userId, "Dana Admin", _tenantId, "corr-1", created.OccurredAt));
        AmbientIdentity.UserId.Should().BeNull("the identity ends with the delivery");
        await _store.Received(1).RecordDeliveredAsync(claim.DeliveryId, Now.UtcDateTime, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeliverDue_GivesTheListenerScopeTheEventsTenant()
    {
        var (dispatcher, _) = Create();
        GivenClaims(Claim(Created(), listener: "GroundUp.Tests.Unit.Events.Outbox.OutboxDispatcherTests+TenantProbe"));

        await dispatcher.DeliverDueAsync();

        _seenTenant.Should().Be(_tenantId);
    }

    [Fact]
    public async Task DeliverDue_AFailingListener_IsRetriedLater_WithTheAttemptCounted()
    {
        var (dispatcher, _) = Create();
        _listener.Throw = new InvalidOperationException("boom");
        var claim = Claim(Created());
        GivenClaims(claim);

        var round = await dispatcher.DeliverDueAsync();

        round.Retrying.Should().Be(1);
        await _store.Received(1).RecordFailedAttemptAsync(
            claim.DeliveryId, 1, "System.InvalidOperationException: boom",
            Arg.Is<DateTime?>(next => next >= Now.UtcDateTime.AddSeconds(4) && next <= Now.UtcDateTime.AddSeconds(6)),
            Now.UtcDateTime, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeliverDue_TheLastAttempt_IsFailed_WithNoNextAttempt()
    {
        var (dispatcher, _) = Create(maxAttempts: 3);
        _listener.Throw = new InvalidOperationException("boom");
        var claim = Claim(Created(), attempts: 2);
        GivenClaims(claim);

        var round = await dispatcher.DeliverDueAsync();

        round.Failed.Should().Be(1);
        await _store.Received(1).RecordFailedAttemptAsync(claim.DeliveryId, 3, Arg.Any<string>(), null, Now.UtcDateTime, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("Some.Gone.EventType", Recording, "Unknown event type")]
    [InlineData(CreatedType, "Some.Gone.Listener", "Unknown listener")]
    public async Task DeliverDue_AnUnknownTypeOrListener_FailsForGood_WithoutLoadingAnything(string type, string listener, string error)
    {
        var (dispatcher, _) = Create();
        var claim = Claim(Created(), listener: listener, type: type);
        GivenClaims(claim);

        var round = await dispatcher.DeliverDueAsync();

        round.Failed.Should().Be(1);
        _listener.Received.Should().BeEmpty();
        await _store.Received(1).RecordFailedAttemptAsync(claim.DeliveryId, 1, Arg.Is<string>(e => e.StartsWith(error)), null, Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeliverDue_AFilterThatThrows_FailsTheAttempt_AndTheListenerIsNotCalled()
    {
        var filter = Substitute.For<IOutboxDeliveryFilter>();
        filter.BeforeDeliveryAsync(default!, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("Failed on purpose"));
        _filters.Add(filter);
        var (dispatcher, _) = Create();
        var created = Created();
        GivenClaims(Claim(created));

        var round = await dispatcher.DeliverDueAsync();

        round.Retrying.Should().Be(1);
        _listener.Received.Should().BeEmpty();
        await filter.Received(1).BeforeDeliveryAsync(
            Arg.Is<OutboxDeliveryContext>(d => d.EventId == created.EventId && d.Listener == Recording && d.Attempt == 1), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeliverDue_WhilePaused_TakesNothing()
    {
        var (dispatcher, control) = Create();
        control.Paused = true;

        var round = await dispatcher.DeliverDueAsync();

        round.Taken.Should().Be(0);
        await _store.DidNotReceiveWithAnyArgs().ClaimAsync(default, default, default, default);
    }

    [Fact]
    public async Task DeliverDue_StoppingMidDelivery_ReleasesIt_WithoutCountingAnAttempt()
    {
        var (dispatcher, _) = Create();
        using var stopping = new CancellationTokenSource();
        _listener.Before = ct =>
        {
            stopping.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        };
        var claim = Claim(Created());
        GivenClaims(claim);

        var round = await dispatcher.DeliverDueAsync(stopping.Token);

        round.Released.Should().Be(1);
        await _store.Received(1).ReleaseAsync(claim.DeliveryId, Arg.Any<CancellationToken>());
        await _store.DidNotReceiveWithAnyArgs().RecordFailedAttemptAsync(default, default, default!, default, default, default);
    }

    [Fact]
    public async Task DeliverDue_AnOutboxThatCannotBeRead_IsSkipped_AndTheRoundEnds()
    {
        var (dispatcher, _) = Create();
        _store.ClaimAsync(default, default, default, default).ThrowsAsyncForAnyArgs(new TimeoutException("db down"));

        var round = await dispatcher.DeliverDueAsync();

        round.Taken.Should().Be(0);
    }

    [Fact]
    public async Task DeleteExpired_DeletesDeliveredEventsOlderThanTheRetention()
    {
        var (dispatcher, _) = Create();
        _store.DeleteDeliveredBeforeAsync(default, default).ReturnsForAnyArgs(4);

        (await dispatcher.DeleteExpiredAsync()).Should().Be(4);

        await _store.Received(1).DeleteDeliveredBeforeAsync(Now.UtcDateTime.AddDays(-30), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Start_WithoutADefaultOutbox_Fails()
    {
        _store.IsDefault.Returns(false);
        var (dispatcher, _) = Create();

        var start = () => dispatcher.StartAsync(CancellationToken.None);

        await start.Should().ThrowAsync<InvalidOperationException>().WithMessage("*AddGroundUpPostgres*");
    }

    /// <summary>A durable listener that notes the tenant its scope has.</summary>
    public sealed class TenantProbe(ITenantContext tenant, OutboxDispatcherTests test) : IDurableEventHandler<EntityCreatedEvent<WidgetDto>>
    {
        public Task HandleAsync(EntityCreatedEvent<WidgetDto> @event, CancellationToken cancellationToken = default)
        {
            test._seenTenant = tenant.TenantId;
            return Task.CompletedTask;
        }
    }
}