using GroundUp.Audit.Core;

namespace GroundUp.Audit;

/// <summary>The descriptions of the audited events that are not record changes (<c>audit.Event&lt;TEvent&gt;</c>), by event type (a singleton).</summary>
public sealed class AuditDescriptions
{
    private readonly Dictionary<Type, Func<object, AuditDescription?>> _byType = [];

    internal void Add<TEvent>(Func<TEvent, AuditDescription?> describe)
        => _byType[typeof(TEvent)] = e => describe((TEvent)e);

    /// <summary>What <paramref name="event"/> means as an entry; null when it is not to be audited.</summary>
    public AuditDescription? Describe<TEvent>(TEvent @event) where TEvent : notnull
        => _byType.TryGetValue(typeof(TEvent), out var describe) ? describe(@event) : null;
}