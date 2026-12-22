using System.Diagnostics;
using GroundUp.Core.Diagnostics;
using Microsoft.Extensions.Logging;

namespace GroundUp.Events;

/// <summary>
/// Runs a request's listeners of an event one after another (GU-123 spans, GU-125 shared by both buses): each under a
/// span of its own; a failure is logged and the next one still runs.
/// </summary>
internal static class EventHandlerInvoker
{
    /// <summary>Runs <paramref name="handle"/> for each of <paramref name="handlers"/>.</summary>
    public static async Task RunAsync<THandler>(
        IEnumerable<THandler> handlers,
        string eventName,
        IEvent @event,
        Func<THandler, Task> handle,
        ILogger logger)
        where THandler : notnull
    {
        foreach (var handler in handlers)
        {
            var handlerName = GroundUpTelemetry.DisplayName(handler.GetType());
            using var activity = GroundUpTelemetry.Events.StartActivity($"handle {eventName}", ActivityKind.Internal);
            activity?.SetTag(GroundUpTelemetry.Tags.EventType, eventName);
            activity?.SetTag(GroundUpTelemetry.Tags.HandlerType, handlerName);
            try
            {
                await handle(handler);
            }
            catch (Exception ex)
            {
                activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
                activity?.SetTag(GroundUpTelemetry.Tags.ErrorType, ex.GetType().FullName);
                logger.LogError(ex,
                    "Event handler {HandlerType} failed for event {EventType} (EventId: {EventId})",
                    handlerName,
                    eventName,
                    @event.EventId);
            }
        }
    }
}