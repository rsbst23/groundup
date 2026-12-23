using GroundUp.Core.Security;

namespace GroundUp.Events.Outbox;

/// <summary>
/// One outbox: the events and deliveries tables of one database context (GU-125). The data project implements it
/// (the app's context and auth's each have one); the events module only uses this interface. Scoped.
/// </summary>
public interface IOutboxStore
{
    /// <summary>The module the tables are named after (<c>ProjectTracker</c>, <c>Auth</c>).</summary>
    string Module { get; }

    /// <summary>Whether events published outside a transaction go here (the app's outbox).</summary>
    bool IsDefault { get; }

    /// <summary>
    /// Stores the event and one Waiting delivery per listener; with no listener the event is Delivered at once. Inside
    /// the context's transaction when one is open (the change and the event are saved together), else on its own.
    /// Saves nothing else the context tracks.
    /// </summary>
    Task WriteAsync(OutboxEventRecord @event, IReadOnlyList<string> listeners, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes up to <paramref name="max"/> Waiting deliveries due at <paramref name="now"/> and not locked, locking them until
    /// <paramref name="lockedUntil"/>; two workers never take the same one.
    /// </summary>
    Task<IReadOnlyList<OutboxClaim>> ClaimAsync(int max, DateTime now, DateTime lockedUntil, CancellationToken cancellationToken = default);

    /// <summary>Marks the delivery Delivered, unlocks it and updates its event's status.</summary>
    Task RecordDeliveredAsync(Guid deliveryId, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a failed attempt: the attempts so far and the error; Waiting until <paramref name="nextAttemptAt"/>, or
    /// Failed when it is null. Unlocks it and updates its event's status.
    /// </summary>
    Task RecordFailedAttemptAsync(Guid deliveryId, int attempts, string error, DateTime? nextAttemptAt, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>Unlocks a delivery that was not attempted (the app is stopping), so another worker takes it at once.</summary>
    Task ReleaseAsync(Guid deliveryId, CancellationToken cancellationToken = default);

    /// <summary>
    /// A list of events for the Events page: <paramref name="filter"/>'s filters and sort (fields <c>type</c>,
    /// <c>status</c>, <c>recordType</c>, <c>recordId</c>, <c>recordLabel</c>, <c>occurredAt</c>, <c>correlationId</c>,
    /// <c>userId</c>; newest first by default), only <paramref name="tenantId"/>'s events when it is set, at most the
    /// first <paramref name="take"/> rows, with the count of all that match. Paging across outboxes is the caller's.
    /// With <paramref name="visibility"/>, events of records the reader may not read are left out (GU-40).
    /// </summary>
    Task<(IReadOnlyList<OutboxEventDto> Rows, int Total)> ListAsync(
        GroundUp.Core.Models.FilterParams filter,
        Guid? tenantId,
        int take,
        RecordVisibilityQuery? visibility = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The record types and scopes of the tagged events of <paramref name="recordTypes"/> (only <paramref name="tenantId"/>'s
    /// when set): what the reader's visibility must be worked out for (GU-40).
    /// </summary>
    Task<IReadOnlyList<(string RecordType, Guid ScopeId)>> TaggedScopesAsync(
        Guid? tenantId, IReadOnlyCollection<string> recordTypes, CancellationToken cancellationToken = default);

    /// <summary>One event with its content and deliveries, or null when this outbox does not hold it.</summary>
    Task<OutboxEventDetailDto?> GetAsync(Guid eventId, CancellationToken cancellationToken = default);

    /// <summary>A Failed delivery of the event back to Waiting, due now, with its attempts reset; false when it is not Failed.</summary>
    Task<bool> RetryAsync(Guid eventId, Guid deliveryId, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>A Failed delivery of the event marked Dismissed (the event can then be Delivered); false when it is not Failed.</summary>
    Task<bool> DismissAsync(Guid eventId, Guid deliveryId, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>Deletes Delivered events completed before <paramref name="before"/>, with their deliveries; returns how many.</summary>
    Task<int> DeleteDeliveredBeforeAsync(DateTime before, CancellationToken cancellationToken = default);
}