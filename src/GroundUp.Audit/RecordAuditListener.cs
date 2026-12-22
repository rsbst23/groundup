using GroundUp.Audit.Core;
using GroundUp.Events;

namespace GroundUp.Audit;

/// <summary>
/// The audit module's listener for an audited record type (GU-39, <c>audit.Record&lt;TDto&gt;()</c>): one entry per created,
/// updated or deleted event, from the outbox. Created holds the record, updated its changed fields, deleted nothing.
/// </summary>
/// <typeparam name="TDto">The audited record type.</typeparam>
public sealed class RecordAuditListener<TDto> :
    IDurableEventHandler<EntityCreatedEvent<TDto>>,
    IDurableEventHandler<EntityUpdatedEvent<TDto>>,
    IDurableEventHandler<EntityDeletedEvent<TDto>>
{
    private readonly AuditEntryWriter _writer;

    /// <summary>Creates the listener (DI).</summary>
    public RecordAuditListener(IAuditRepository repository, IEventDeliveryContext delivery)
    {
        _writer = new AuditEntryWriter(repository, delivery);
    }

    /// <inheritdoc />
    public Task HandleAsync(EntityCreatedEvent<TDto> @event, CancellationToken cancellationToken = default)
        => _writer.WriteAsync(@event, AuditEntryWriter.RecordOf(@event), AuditActions.Created, null, @event.Entity, cancellationToken);

    /// <inheritdoc />
    public Task HandleAsync(EntityUpdatedEvent<TDto> @event, CancellationToken cancellationToken = default)
        => _writer.WriteAsync(@event, AuditEntryWriter.RecordOf(@event), AuditActions.Updated, null, @event.Changes, cancellationToken);

    /// <inheritdoc />
    public Task HandleAsync(EntityDeletedEvent<TDto> @event, CancellationToken cancellationToken = default)
        => _writer.WriteAsync(@event, AuditEntryWriter.RecordOf(@event), AuditActions.Deleted, null, null, cancellationToken);
}