using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Events.Outbox;

/// <summary>
/// The app's durable listeners by event type (GU-125), read from the service registrations the first time it is asked
/// (after the app is built, so listeners registered after <c>AddGroundUpEvents</c> count). The outbox stores one
/// delivery per listener, and the worker finds an event type and a listener by their stable names only among these:
/// a name read from the database never loads any other type.
/// </summary>
public sealed class DurableListenerRegistry
{
    private readonly Lazy<Snapshot> _snapshot;

    /// <summary>Creates the registry over <paramref name="services"/>, read later.</summary>
    public DurableListenerRegistry(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _snapshot = new Lazy<Snapshot>(() => Read(services), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>The listener types of <paramref name="eventType"/>, in registration order (none when it has none).</summary>
    public IReadOnlyList<Type> ListenersOf(Type eventType)
        => _snapshot.Value.Listeners.TryGetValue(eventType, out var listeners) ? listeners : [];

    /// <summary>Every durable listener type, once each, in registration order (for a list of listeners, such as Dev tools).</summary>
    public IReadOnlyList<Type> AllListeners => _snapshot.Value.Listeners.Values.SelectMany(l => l).Distinct().ToList();

    /// <summary>Whether <paramref name="eventType"/> has a durable listener.</summary>
    public bool HasListeners(Type eventType) => ListenersOf(eventType).Count > 0;

    /// <summary>The event type with the stable name <paramref name="name"/>, among those with a durable listener.</summary>
    public bool TryGetEventType(string name, out Type eventType)
    {
        if (_snapshot.Value.EventTypes.TryGetValue(name, out var found))
        {
            eventType = found;
            return true;
        }
        eventType = null!;
        return false;
    }

    /// <summary>The listener of <paramref name="eventType"/> with the stable name <paramref name="name"/>.</summary>
    public bool TryGetListener(Type eventType, string name, out Type listenerType)
    {
        var found = ListenersOf(eventType).FirstOrDefault(type => EventTypeNames.Of(type) == name);
        listenerType = found!;
        return found is not null;
    }

    /// <summary>Durable listeners registered with a factory: the outbox cannot name them, so they are not given events.</summary>
    public IReadOnlyList<Type> RegisteredWithAFactory => _snapshot.Value.Unnamed;

    private static Snapshot Read(IServiceCollection services)
    {
        var listeners = new Dictionary<Type, List<Type>>();
        var unnamed = new List<Type>();
        foreach (var descriptor in services)
        {
            var service = descriptor.ServiceType;
            if (!service.IsGenericType || service.GetGenericTypeDefinition() != typeof(IDurableEventHandler<>) || descriptor.IsKeyedService)
                continue;
            var eventType = service.GetGenericArguments()[0];
            var implementation = descriptor.ImplementationType ?? descriptor.ImplementationInstance?.GetType();
            if (implementation is null)
            {
                unnamed.Add(service);
                continue;
            }
            if (!listeners.TryGetValue(eventType, out var list))
                listeners[eventType] = list = [];
            if (!list.Contains(implementation))
                list.Add(implementation);
        }
        var eventTypes = listeners.Keys.ToDictionary(EventTypeNames.Of);
        return new Snapshot(listeners.ToDictionary(p => p.Key, p => (IReadOnlyList<Type>)p.Value), eventTypes, unnamed);
    }

    private sealed record Snapshot(
        IReadOnlyDictionary<Type, IReadOnlyList<Type>> Listeners,
        IReadOnlyDictionary<string, Type> EventTypes,
        IReadOnlyList<Type> Unnamed);
}