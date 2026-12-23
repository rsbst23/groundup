using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using GroundUp.Core;
using GroundUp.Core.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Events.Outbox;

/// <summary>
/// The outbox worker (GU-125): a hosted service inside the app, started with it once the app has started (after the
/// startup migration). Each round it takes a batch of due deliveries from every outbox, delivers each in a scope of its
/// own with the event's organization, user and correlation ID, and records the result: Delivered, or a failed attempt
/// retried after <see cref="OutboxRetry.Delay"/> until <see cref="OutboxOptions.MaxAttempts"/>, then Failed. It wakes on
/// <see cref="OutboxSignal"/> or every <see cref="OutboxOptions.PollInterval"/>, and deletes old Delivered events every
/// <see cref="OutboxOptions.RetentionSweepInterval"/>. A failure never stops the loop.
/// </summary>
public sealed class OutboxDispatcher : BackgroundService, IOutboxDispatcher
{
    private const int MaxErrorLength = 2000;

    private static readonly MethodInfo InvokeMethod =
        typeof(OutboxDispatcher).GetMethod(nameof(InvokeTyped), BindingFlags.NonPublic | BindingFlags.Static)!;

    private static readonly ConcurrentDictionary<Type, Func<object, object, CancellationToken, Task>> Invokers = new();

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly OutboxOptions _options;
    private readonly DurableListenerRegistry _registry;
    private readonly IOutboxControl _control;
    private readonly OutboxSignal _signal;
    private readonly TimeProvider _time;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly ILogger<OutboxDispatcher> _logger;

    /// <summary>Creates the worker (a singleton).</summary>
    public OutboxDispatcher(
        IServiceScopeFactory scopeFactory,
        IOptions<OutboxOptions> options,
        DurableListenerRegistry registry,
        IOutboxControl control,
        OutboxSignal signal,
        TimeProvider time,
        IHostApplicationLifetime lifetime,
        ILogger<OutboxDispatcher> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _registry = registry;
        _control = control;
        _signal = signal;
        _time = time;
        _lifetime = lifetime;
        _logger = logger;
    }

    /// <summary>Checks the app has a default outbox (it fails to start without one), then starts the loop.</summary>
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            if (!scope.ServiceProvider.GetServices<IOutboxStore>().Any(store => store.IsDefault))
            {
                throw new InvalidOperationException(
                    "UseOutbox needs the app's outbox store: register the app's database with AddGroundUpPostgres<TContext>().");
            }
        }
        foreach (var service in _registry.RegisteredWithAFactory)
        {
            _logger.LogWarning(
                "{ServiceType} is registered with a factory: the outbox cannot name it, so it is not given events. Register it by its type",
                GroundUpTelemetry.DisplayName(service));
        }
        await base.StartAsync(cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.RunInBackground)
            return;
        if (!await WaitForStartAsync(stoppingToken))
            return;

        var lastSweep = _time.GetUtcNow();
        while (!stoppingToken.IsCancellationRequested)
        {
            var busy = false;
            try
            {
                var round = await DeliverDueAsync(stoppingToken);
                busy = round.Taken > 0;
                if (_time.GetUtcNow() - lastSweep >= _options.RetentionSweepInterval)
                {
                    lastSweep = _time.GetUtcNow();
                    await DeleteExpiredAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An outbox round failed");
            }

            // A full round may have left more: go again at once; else wait for a new event or the poll
            if (busy)
                continue;
            try
            {
                await _signal.WaitAsync(_options.PollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <inheritdoc />
    public async Task<OutboxRound> DeliverDueAsync(CancellationToken cancellationToken = default)
    {
        if (_control.Paused)
            return new OutboxRound(0, 0, 0, 0);

        int delivered = 0, retrying = 0, failed = 0, released = 0;
        await using var scope = _scopeFactory.CreateAsyncScope();
        foreach (var store in scope.ServiceProvider.GetServices<IOutboxStore>())
        {
            IReadOnlyList<OutboxClaim> claims;
            try
            {
                var now = _time.GetUtcNow().UtcDateTime;
                claims = await store.ClaimAsync(_options.BatchSize, now, now + _options.Lease, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "The {Module} outbox could not be read; it is tried again next round", store.Module);
                continue;
            }

            foreach (var claim in claims)
            {
                switch (await DeliverAsync(store, claim, cancellationToken))
                {
                    case Outcome.Delivered: delivered++; break;
                    case Outcome.Retrying: retrying++; break;
                    case Outcome.Failed: failed++; break;
                    default: released++; break;
                }
            }
        }
        return new OutboxRound(delivered, retrying, failed, released);
    }

    /// <inheritdoc />
    public async Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default)
    {
        var before = _time.GetUtcNow().UtcDateTime - _options.Retention;
        var deleted = 0;
        await using var scope = _scopeFactory.CreateAsyncScope();
        foreach (var store in scope.ServiceProvider.GetServices<IOutboxStore>())
        {
            try
            {
                deleted += await store.DeleteDeliveredBeforeAsync(before, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Old events of the {Module} outbox could not be deleted", store.Module);
            }
        }
        return deleted;
    }

    private async Task<Outcome> DeliverAsync(IOutboxStore store, OutboxClaim claim, CancellationToken cancellationToken)
    {
        if (!_registry.TryGetEventType(claim.Type, out var eventType))
            return await FailForGoodAsync(store, claim, $"Unknown event type {claim.Type}: no registered durable listener handles it.");
        if (!_registry.TryGetListener(eventType, claim.Listener, out var listenerType))
            return await FailForGoodAsync(store, claim, $"Unknown listener {claim.Listener}: it is not registered for {claim.Type}.");

        var eventName = GroundUpTelemetry.DisplayName(eventType);
        var listenerName = GroundUpTelemetry.DisplayName(listenerType);
        using var run = BackgroundRun.Start(_logger, $"deliver {eventName} to {listenerName}", claim.CorrelationId, claim.TraceParent);
        Activity.Current?.SetTag(GroundUpTelemetry.Tags.EventType, eventName);
        Activity.Current?.SetTag(GroundUpTelemetry.Tags.EventId, claim.EventId.ToString());
        Activity.Current?.SetTag(GroundUpTelemetry.Tags.HandlerType, listenerName);
        using var identity = AmbientIdentity.Begin(claim.UserId);
        // GU-39: the listener reads the event's who, where and when through IEventDeliveryContext
        using var delivery = EventDelivery.Begin(new EventDeliveryInfo(
            claim.EventId, claim.UserId, claim.UserName, claim.TenantId, claim.CorrelationId, claim.OccurredAt ?? _time.GetUtcNow().UtcDateTime,
            claim.AccessScopeId is Guid scopeId ? new GroundUp.Core.Security.RecordAccessTag(scopeId, claim.AccessKey) : null));
        try
        {
            var @event = JsonSerializer.Deserialize(claim.Content, eventType, EventJson.Options)
                         ?? throw new InvalidOperationException($"The stored content of event {claim.EventId} is empty.");
            await using var scope = _scopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;
            if (services.GetService<TenantContext>() is { } tenant)
                tenant.TenantId = claim.TenantId ?? Guid.Empty;

            foreach (var filter in services.GetServices<IOutboxDeliveryFilter>())
                await filter.BeforeDeliveryAsync(new OutboxDeliveryContext(claim.EventId, claim.Type, claim.Listener, claim.Attempts + 1), cancellationToken);

            var listener = services.GetServices(typeof(IDurableEventHandler<>).MakeGenericType(eventType))
                               .FirstOrDefault(handler => handler?.GetType() == listenerType)
                           ?? throw new InvalidOperationException($"{listenerName} could not be resolved.");
            await InvokerOf(eventType)(listener, @event, cancellationToken);

            await store.RecordDeliveredAsync(claim.DeliveryId, _time.GetUtcNow().UtcDateTime, CancellationToken.None);
            return Outcome.Delivered;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopping: not an attempt; unlocked so another copy of the app takes it at once
            await TryAsync(() => store.ReleaseAsync(claim.DeliveryId, CancellationToken.None), claim);
            return Outcome.Released;
        }
        catch (Exception ex)
        {
            run.Fail(ex);
            var attempts = claim.Attempts + 1;
            var finalAttempt = attempts >= _options.MaxAttempts;
            var now = _time.GetUtcNow().UtcDateTime;
            DateTime? next = finalAttempt ? null : now + OutboxRetry.Delay(attempts, Random.Shared.NextDouble());
            if (finalAttempt)
                _logger.LogError(ex, "Delivering {EventType} (EventId: {EventId}) to {Listener} failed for good after {Attempts} attempts", eventName, claim.EventId, listenerName, attempts);
            else
                _logger.LogWarning(ex, "Delivering {EventType} (EventId: {EventId}) to {Listener} failed (attempt {Attempts}); it is retried at {NextAttemptAt}", eventName, claim.EventId, listenerName, attempts, next);
            await TryAsync(() => store.RecordFailedAttemptAsync(claim.DeliveryId, attempts, Describe(ex), next, now, CancellationToken.None), claim);
            return finalAttempt ? Outcome.Failed : Outcome.Retrying;
        }
    }

    private async Task<Outcome> FailForGoodAsync(IOutboxStore store, OutboxClaim claim, string error)
    {
        _logger.LogError("Event {EventId} cannot be delivered to {Listener}: {Error}", claim.EventId, claim.Listener, error);
        await TryAsync(() => store.RecordFailedAttemptAsync(
            claim.DeliveryId, claim.Attempts + 1, error, null, _time.GetUtcNow().UtcDateTime, CancellationToken.None), claim);
        return Outcome.Failed;
    }

    /// <summary>Recording a result can fail too (the database is down): logged; the lock expires and the delivery is taken again.</summary>
    private async Task TryAsync(Func<Task> record, OutboxClaim claim)
    {
        try
        {
            await record();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "The result of delivering event {EventId} to {Listener} could not be recorded; it is delivered again after its lock expires", claim.EventId, claim.Listener);
        }
    }

    private async Task<bool> WaitForStartAsync(CancellationToken stoppingToken)
    {
        if (_lifetime.ApplicationStarted.IsCancellationRequested)
            return true;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var onStarted = _lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        using var onStopping = stoppingToken.Register(() => started.TrySetCanceled());
        try
        {
            await started.Task;
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private static string Describe(Exception exception)
    {
        var text = $"{exception.GetType().FullName}: {exception.Message}";
        return text.Length <= MaxErrorLength ? text : text[..MaxErrorLength];
    }

    private static Func<object, object, CancellationToken, Task> InvokerOf(Type eventType)
        => Invokers.GetOrAdd(eventType, static type =>
            (Func<object, object, CancellationToken, Task>)InvokeMethod.MakeGenericMethod(type)
                .CreateDelegate(typeof(Func<object, object, CancellationToken, Task>)));

    private static Task InvokeTyped<T>(object listener, object @event, CancellationToken cancellationToken) where T : IEvent
        => ((IDurableEventHandler<T>)listener).HandleAsync((T)@event, cancellationToken);

    private enum Outcome
    {
        Delivered,
        Retrying,
        Failed,
        Released,
    }
}
