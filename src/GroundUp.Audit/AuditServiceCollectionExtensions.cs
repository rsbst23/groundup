using GroundUp.Audit.Core;
using GroundUp.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GroundUp.Audit;

/// <summary>Registers the audit module (GU-39).</summary>
public static class AuditServiceCollectionExtensions
{
    /// <summary>
    /// Registers the audit module: <see cref="IAuditService"/>, the manual entries' listener, and what
    /// <paramref name="configure"/> audits (<c>audit.Record&lt;IssueDto&gt;()</c>, <c>audit.Event&lt;TEvent&gt;(...)</c>, a
    /// retention). The storage is <c>AddGroundUpAuditPostgres</c>. Entries are written by durable listeners: through the
    /// outbox (<c>UseOutbox</c>) after the change is saved, retried when they fail; without it, in the request after the
    /// change, where a failure is logged and the change stands. Call after <c>AddGroundUpEvents</c>.
    /// </summary>
    public static IServiceCollection AddGroundUpAudit(this IServiceCollection services, Action<AuditBuilder>? configure = null)
    {
        var descriptions = new AuditDescriptions();
        var builder = new AuditBuilder(services, descriptions);
        configure?.Invoke(builder);

        services.TryAddSingleton(descriptions);
        services.TryAddSingleton<IEventDeliveryContext, EventDeliveryContext>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<AuditOptions>().Configure(o => o.Retention = builder.Options.Retention);
        services.TryAddScoped<IAuditService, AuditService>();
        services.AddScoped<IDurableEventHandler<AuditEntryRequestedEvent>, ManualAuditListener>();
        if (builder.Options.Retention is not null)
            services.AddHostedService<AuditRetentionSweeper>();
        return services;
    }
}