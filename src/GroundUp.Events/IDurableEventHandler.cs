namespace GroundUp.Events;

/// <summary>
/// A listener that must not miss an event (GU-125), for example the audit log or a webhook. With the outbox on
/// (<see cref="EventsOptions.UseOutbox"/>) it is called by the outbox worker after the change is saved, retried when
/// it fails, and called once per event when it succeeds; with the outbox off it runs in the request after the
/// <see cref="IEventHandler{T}"/> listeners, like them.
/// <para>
/// <b>Be idempotent by <see cref="IEvent.EventId"/>:</b> if the app stops after the listener did its work but before
/// its success was recorded, it is called again for the same event. Events of one record can also arrive out of
/// order when one is retried: order by <see cref="IEvent.OccurredAt"/> where it matters.
/// </para>
/// <para>
/// Register it by its type (<c>services.AddScoped&lt;IDurableEventHandler&lt;MyEvent&gt;, MyListener&gt;()</c>), not with
/// a factory: the outbox finds a listener by its type's name. It handles the exact event type it names. A listener
/// added later is not given events stored before it was registered.
/// </para>
/// </summary>
/// <typeparam name="T">The event type.</typeparam>
public interface IDurableEventHandler<in T> where T : IEvent
{
    /// <summary>Handles the event. Throw to have the delivery retried.</summary>
    Task HandleAsync(T @event, CancellationToken cancellationToken = default);
}
