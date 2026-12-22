using GroundUp.Audit.Core;
using GroundUp.Events;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Audit;

/// <summary>What the app audits (GU-39), in <c>AddGroundUpAudit(audit =&gt; ...)</c>.</summary>
public sealed class AuditBuilder
{
    private readonly IServiceCollection _services;
    private readonly AuditDescriptions _descriptions;
    private readonly HashSet<Type> _records = [];
    private readonly HashSet<Type> _events = [];

    internal AuditBuilder(IServiceCollection services, AuditDescriptions descriptions)
    {
        _services = services;
        _descriptions = descriptions;
    }

    /// <summary>The app's options: the retention.</summary>
    public AuditOptions Options { get; } = new();

    /// <summary>
    /// Audits <typeparamref name="TDto"/>'s created, updated and deleted events: the record when created, its changed
    /// fields when updated, that it was deleted.
    /// </summary>
    public AuditBuilder Record<TDto>()
    {
        if (!_records.Add(typeof(TDto)))
            return this;
        _services.AddScoped<IDurableEventHandler<EntityCreatedEvent<TDto>>, RecordAuditListener<TDto>>();
        _services.AddScoped<IDurableEventHandler<EntityUpdatedEvent<TDto>>, RecordAuditListener<TDto>>();
        _services.AddScoped<IDurableEventHandler<EntityDeletedEvent<TDto>>, RecordAuditListener<TDto>>();
        return this;
    }

    /// <summary>
    /// Audits another event with the entry <paramref name="describe"/> makes from it (null: not this one), for example a
    /// framework event about a member.
    /// </summary>
    public AuditBuilder Event<TEvent>(Func<TEvent, AuditDescription?> describe) where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(describe);
        _descriptions.Add(describe);
        if (_events.Add(typeof(TEvent)))
            _services.AddScoped<IDurableEventHandler<TEvent>, EventAuditListener<TEvent>>();
        return this;
    }

    /// <summary>Keeps entries for <paramref name="retention"/> (forever by default).</summary>
    public AuditBuilder Retain(TimeSpan retention)
    {
        if (retention <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(retention), "The retention must be positive.");
        Options.Retention = retention;
        return this;
    }
}