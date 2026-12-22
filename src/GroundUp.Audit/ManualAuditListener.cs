using GroundUp.Audit.Core;
using GroundUp.Events;

namespace GroundUp.Audit;

/// <summary>Writes the manual entries (GU-39): <see cref="AuditEntryRequestedEvent"/>, published by <c>IAuditService.LogAsync</c>.</summary>
public sealed class ManualAuditListener : IDurableEventHandler<AuditEntryRequestedEvent>
{
    private readonly AuditEntryWriter _writer;

    /// <summary>Creates the listener (DI).</summary>
    public ManualAuditListener(IAuditRepository repository, IEventDeliveryContext delivery)
    {
        _writer = new AuditEntryWriter(repository, delivery);
    }

    /// <inheritdoc />
    public Task HandleAsync(AuditEntryRequestedEvent @event, CancellationToken cancellationToken = default)
        => _writer.WriteAsync(@event, AuditEntryWriter.RecordOf(@event), @event.Action, @event.Description, @event.Details, cancellationToken);
}