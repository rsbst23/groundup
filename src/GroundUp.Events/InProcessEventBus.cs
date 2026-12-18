using System.Diagnostics;
using GroundUp.Core.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GroundUp.Events;

/// <summary>
/// In-process event bus that resolves handlers from the DI container
/// and invokes them sequentially. Handler exceptions are caught, logged,
/// and swallowed — they never propagate to the publisher.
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

        var handlers = _serviceProvider.GetServices<IEventHandler<T>>();

        foreach (var handler in handlers)
        {
            var handlerName = GroundUpTelemetry.DisplayName(handler.GetType());
            using var handle = GroundUpTelemetry.Events.StartActivity($"handle {eventName}", ActivityKind.Internal);
            handle?.SetTag(GroundUpTelemetry.Tags.EventType, eventName);
            handle?.SetTag(GroundUpTelemetry.Tags.HandlerType, handlerName);
            try
            {
                await handler.HandleAsync(@event, cancellationToken);
            }
            catch (Exception ex)
            {
                handle?.SetStatus(ActivityStatusCode.Error, ex.Message);
                handle?.SetTag(GroundUpTelemetry.Tags.ErrorType, ex.GetType().FullName);
                _logger.LogError(ex,
                    "Event handler {HandlerType} failed for event {EventType} (EventId: {EventId})",
                    handlerName,
                    eventName,
                    @event.EventId);
            }
        }
    }
}
