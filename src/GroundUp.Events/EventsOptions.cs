using GroundUp.Events.Outbox;

namespace GroundUp.Events;

/// <summary>
/// How the app delivers its events (GU-125), chosen when it registers the events module. By default every listener runs
/// in the request and nothing is stored, as before; <see cref="UseOutbox"/> stores events in the same database
/// transaction as the change and delivers them to durable listeners from a background worker. A broker package later
/// adds its own option here, delivering from the same outbox. Services that publish and listeners do not change.
/// </summary>
public sealed class EventsOptions
{
    internal bool OutboxEnabled { get; private set; }

    internal Action<OutboxOptions>? ConfigureOutbox { get; private set; }

    /// <summary>
    /// Turns the outbox on. Each data project that holds an outbox registers its store (the app's
    /// <c>AddGroundUpPostgres</c>; auth's <c>AddGroundUpAuthPostgres</c>).
    /// </summary>
    /// <param name="configure">The outbox's options, or null for the defaults.</param>
    public EventsOptions UseOutbox(Action<OutboxOptions>? configure = null)
    {
        OutboxEnabled = true;
        ConfigureOutbox = configure;
        return this;
    }
}