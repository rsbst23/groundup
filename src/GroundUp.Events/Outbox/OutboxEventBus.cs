using System.Diagnostics;
using System.Text.Json;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Events.Outbox;

/// <summary>
/// The event bus of an app with the outbox (GU-125). An event that is stored (it has a durable listener, or the app
/// stores every event) is written with one delivery per durable listener: inside a unit of work's transaction
/// (<see cref="OutboxScope"/>) in that transaction, its immediate listeners running after the commit; outside one in the
/// app's outbox at once, then its immediate listeners. An event that is not stored is published as by
/// <see cref="InProcessEventBus"/>, less the durable listeners (there are none). Durable listeners never run here: the
/// worker calls them.
/// </summary>
public sealed class OutboxEventBus : IEventBus
{
    private readonly IServiceProvider _serviceProvider;
    private readonly OutboxOptions _options;
    private readonly DurableListenerRegistry _registry;
    private readonly OutboxSignal _signal;
    private readonly TimeProvider _time;
    private readonly ILogger<OutboxEventBus> _logger;

    /// <summary>Creates the bus for one scope (a request).</summary>
    public OutboxEventBus(
        IServiceProvider serviceProvider,
        IOptions<OutboxOptions> options,
        DurableListenerRegistry registry,
        OutboxSignal signal,
        TimeProvider time,
        ILogger<OutboxEventBus> logger)
    {
        _serviceProvider = serviceProvider;
        _options = options.Value;
        _registry = registry;
        _signal = signal;
        _time = time;
        _logger = logger;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Inside a transaction, a failure to write the event is thrown, so the change is rolled back with it; outside one it
    /// is logged and the immediate listeners still run.
    /// </remarks>
    public async Task PublishAsync<T>(T @event, CancellationToken cancellationToken = default) where T : IEvent
    {
        ArgumentNullException.ThrowIfNull(@event);
        var eventName = GroundUpTelemetry.DisplayName(typeof(T));
        using var publish = GroundUpTelemetry.Events.StartActivity($"publish {eventName}", ActivityKind.Internal);
        publish?.SetTag(GroundUpTelemetry.Tags.EventType, eventName);
        publish?.SetTag(GroundUpTelemetry.Tags.EventId, @event.EventId.ToString());

        if (!IsStored(typeof(T)))
        {
            await RunImmediateAsync(@event, eventName, cancellationToken);
            return;
        }

        var record = RecordOf(@event);
        var listeners = _registry.ListenersOf(typeof(T)).Select(EventTypeNames.Of).ToList();
        var now = _time.GetUtcNow().UtcDateTime;
        var scope = OutboxScope.Current;
        if (scope is not null)
        {
            await scope.Store.WriteAsync(record, listeners, now, cancellationToken);
            scope.AfterCommit(async ct =>
            {
                await RunImmediateAsync(@event, eventName, ct);
                _signal.Notify();
            });
            return;
        }

        try
        {
            await DefaultStore().WriteAsync(record, listeners, now, cancellationToken);
            _signal.Notify();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Event {EventType} (EventId: {EventId}) could not be stored in the outbox", eventName, @event.EventId);
        }
        await RunImmediateAsync(@event, eventName, cancellationToken);
    }

    private bool IsStored(Type eventType)
        => _registry.HasListeners(eventType)
           || (_options.Store == OutboxStoring.All && !_options.IsSkipped(eventType));

    private Task RunImmediateAsync<T>(T @event, string eventName, CancellationToken cancellationToken) where T : IEvent
        => EventHandlerInvoker.RunAsync(
            _serviceProvider.GetServices<IEventHandler<T>>(), eventName, @event,
            handler => handler.HandleAsync(@event, cancellationToken), _logger);

    private IOutboxStore DefaultStore()
        => _serviceProvider.GetServices<IOutboxStore>().FirstOrDefault(store => store.IsDefault)
           ?? throw new InvalidOperationException(
               "The outbox has no default store: register the app's database with AddGroundUpPostgres<TContext>().");

    private OutboxEventRecord RecordOf<T>(T @event) where T : IEvent
    {
        var tenantId = @event.TenantId ?? NonEmpty(_serviceProvider.GetService<ITenantContext>()?.TenantId);
        var userId = @event.UserId ?? NonEmpty(_serviceProvider.GetService<ICurrentUser>()?.UserId) ?? AmbientIdentity.UserId;
        var entity = @event as IEntityEvent;
        return new OutboxEventRecord(
            @event.EventId,
            EventTypeNames.Of(typeof(T)),
            tenantId,
            userId,
            // The registered context, else the framework's async-local one (a host without the API module)
            (_serviceProvider.GetService<ICorrelationContext>() ?? new CorrelationContext()).CorrelationId,
            Activity.Current?.Id,
            @event.OccurredAt.Kind == DateTimeKind.Utc ? @event.OccurredAt : @event.OccurredAt.ToUniversalTime(),
            entity?.RecordType,
            entity?.RecordId,
            entity?.RecordLabel,
            JsonSerializer.Serialize(@event, typeof(T), EventJson.Options));
    }

    private static Guid? NonEmpty(Guid? id) => id is { } value && value != Guid.Empty ? value : null;
}
