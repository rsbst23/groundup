using GroundUp.Events.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GroundUp.Events;

/// <summary>
/// Extension methods for registering GroundUp event bus services
/// with the dependency injection container.
/// </summary>
public static class EventsServiceCollectionExtensions
{
    /// <summary>
    /// Registers the event bus as a scoped implementation of <see cref="IEventBus"/>: by default the in-process bus
    /// (every listener in the request, nothing stored); with <see cref="EventsOptions.UseOutbox"/> the outbox bus, the
    /// outbox worker as a hosted service, and their options (GU-125).
    /// <para>
    /// Scoped, not singleton: the bus resolves handlers from the provider it was created with,
    /// and handlers are usually scoped (they use a DbContext, caches, the current user). A
    /// singleton bus would resolve them from the root provider, which throws under scope
    /// validation (Development) and otherwise keeps scoped services alive for the app's lifetime.
    /// A scoped bus runs handlers in the publisher's scope. Singleton handlers still resolve.
    /// </para>
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">How events are delivered, or null for the in-process bus.</param>
    /// <returns>The service collection for method chaining.</returns>
    public static IServiceCollection AddGroundUpEvents(this IServiceCollection services, Action<EventsOptions>? configure = null)
    {
        var options = new EventsOptions();
        configure?.Invoke(options);

        services.TryAddSingleton(new DurableListenerRegistry(services));
        services.TryAddSingleton<IEventDeliveryContext, EventDeliveryContext>();
        if (!options.OutboxEnabled)
        {
            services.AddScoped<IEventBus, InProcessEventBus>();
            return services;
        }

        var outbox = services.AddOptions<OutboxOptions>();
        if (options.ConfigureOutbox is not null)
            outbox.Configure(options.ConfigureOutbox);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<OutboxSignal>();
        services.TryAddSingleton<IOutboxControl, OutboxControl>();
        services.AddScoped<IEventBus, OutboxEventBus>();
        services.TryAddSingleton<OutboxDispatcher>();
        services.TryAddSingleton<IOutboxDispatcher>(sp => sp.GetRequiredService<OutboxDispatcher>());
        services.AddHostedService(sp => sp.GetRequiredService<OutboxDispatcher>());
        return services;
    }
}