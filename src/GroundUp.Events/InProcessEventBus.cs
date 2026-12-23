using System.Diagnostics;
using GroundUp.Core.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GroundUp.Events;

/// <summary>
/// In-process event bus that resolves handlers from the DI container
/// and invokes them sequentially. Handler exceptions are caught, logged,
/// and swallowed — they never propagate to the publisher.
/// <para>
/// The bus of an app without the outbox (GU-125): the <see cref="IEventHandler{T}"/> listeners run first, then the
/// <see cref="IDurableEventHandler{T}"/> ones, all in the request, so an app works the same with either choice.
/// </para>
/// </summary>
public sealed class InProcessEventBus : IEventBus
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<InProcessEventBus> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="InProcessEventBus"/>.
    /// </summary>
    /// <param name="serviceProvider">The DI container for resolving handlers.</param>
    /// <param name="logger">Logger for recording handler failures.</param>
    public InProcessEventBus(IServiceProvider serviceProvider, ILogger<InProcessEventBus> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task PublishAsync<T>(T @event, CancellationToken cancellationToken = default) where T : IEvent
    {
        // GU-123: a span for the publish and one per handler, under the request's (or background run's) span. Without a
        // listener StartActivity returns null and nothing is recorded
        var eventName = GroundUpTelemetry.DisplayName(typeof(T));
        using var publish = GroundUpTelemetry.Events.StartActivity($"publish {eventName}", ActivityKind.Internal);
        publish?.SetTag(GroundUpTelemetry.Tags.EventType, eventName);
        publish?.SetTag(GroundUpTelemetry.Tags.EventId, @event.EventId.ToString());

        // GU-39: listeners read who and where through IEventDeliveryContext, as in an outbox delivery
        // GU-40: the record's tag, so a listener (the audit log) can keep it with what it writes
        var tag = await EventRecordTags.OfAsync(@event, _serviceProvider, cancellationToken);
        using var delivery = EventDelivery.Begin(EventPublisherIdentity.Of(@event, _serviceProvider) with { Access = tag });
        await EventHandlerInvoker.RunAsync(
            _serviceProvider.GetServices<IEventHandler<T>>(), eventName, @event,
            handler => handler.HandleAsync(@event, cancellationToken), _logger);
        await EventHandlerInvoker.RunAsync(
            _serviceProvider.GetServices<IDurableEventHandler<T>>(), eventName, @event,
            handler => handler.HandleAsync(@event, cancellationToken), _logger);
    }
}