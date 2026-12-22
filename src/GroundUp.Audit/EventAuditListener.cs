using GroundUp.Audit.Core;
using GroundUp.Events;

namespace GroundUp.Audit;

/// <summary>The audit module's listener for an audited event that is not a record change (GU-39, <c>audit.Event&lt;TEvent&gt;</c>).</summary>
/// <typeparam name="TEvent">The audited event type.</typeparam>
public sealed class EventAuditListener<TEvent> : IDurableEventHandler<TEvent> where TEvent : IEvent
{
    private readonly AuditEntryWriter _writer;
    private readonly AuditDescriptions _descriptions;

    /// <summary>Creates the listener (DI).</summary>
    public EventAuditListener(IAuditRepository repository, IEventDeliveryContext delivery, AuditDescriptions descriptions)
    {
        _writer = new AuditEntryWriter(repository, delivery);
        _descriptions = descriptions;
    }

    /// <inheritdoc />
    public Task HandleAsync(TEvent @event, CancellationToken cancellationToken = default)
    {
        var described = _descriptions.Describe(@event);
        return described is null
            ? Task.CompletedTask
            : _writer.WriteAsync(@event, described.Record, described.Action, described.Description, described.Details, cancellationToken);
    }
}