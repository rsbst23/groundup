using System.Text.Json;
using GroundUp.Audit.Core;
using GroundUp.Events;
using GroundUp.Events.Outbox;

namespace GroundUp.Audit;

/// <summary>
/// Writes one entry for an event (GU-39), with who, where and when from the delivery context (the stored event's, or the
/// request's with the outbox off), else from the event. A redelivered event adds nothing (the repository's unique event id).
/// </summary>
internal sealed class AuditEntryWriter
{
    private readonly IAuditRepository _repository;
    private readonly IEventDeliveryContext _delivery;

    public AuditEntryWriter(IAuditRepository repository, IEventDeliveryContext delivery)
    {
        _repository = repository;
        _delivery = delivery;
    }

    public Task WriteAsync(IEvent @event, AuditRecord? record, string action, string? description, object? values, CancellationToken cancellationToken)
    {
        var context = _delivery.Current is { } current && current.EventId == @event.EventId ? current : null;
        var entry = new AuditEntryDto(
            Guid.Empty,
            @event.EventId,
            context?.TenantId ?? @event.TenantId,
            context?.UserId ?? @event.UserId,
            context?.UserName,
            context?.OccurredAt ?? @event.OccurredAt,
            context?.CorrelationId,
            record?.Type,
            record?.Id,
            record?.Label,
            action,
            description,
            Json(values),
            context?.Access?.ScopeId,
            context?.Access?.AccessKey);
        return _repository.AddAsync(entry, cancellationToken);
    }

    /// <summary>The values as JSON, the API's way (camelCase); a JSON element as it is.</summary>
    private static JsonElement? Json(object? values) => values switch
    {
        null => null,
        JsonElement element => element,
        _ => JsonSerializer.SerializeToElement(values, values.GetType(), EventJson.Options),
    };

    /// <summary>The record an entity event is about.</summary>
    public static AuditRecord RecordOf(IEntityEvent @event) => new(@event.RecordType, @event.RecordId, @event.RecordLabel);
}