using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Events.Outbox;

namespace GroundUp.Services.Events;

/// <summary>
/// The stored events of every outbox of the app (GU-125), for an Events page: listed, opened, and a failed delivery
/// retried or dismissed. The caller sees the events <see cref="GroundUp.Core.Abstractions.IScopeWideAuthorizer"/> allows
/// (<c>events.read</c>; <c>events.retry</c> to retry and dismiss).
/// </summary>
public interface IEventsService
{
    /// <summary>
    /// A page of events, newest first unless sorted (<c>occurredAt</c>, <c>type</c>, <c>status</c>, <c>recordLabel</c>),
    /// filtered by <c>type</c>, <c>status</c>, <c>recordType</c>, <c>recordId</c>, <c>recordLabel</c>, <c>occurredAt</c>,
    /// <c>correlationId</c> and <c>userId</c>. Only the events the caller may read; none without <c>events.read</c>.
    /// </summary>
    Task<OperationResult<PaginatedData<OutboxEventDto>>> ListAsync(FilterParams filter, CancellationToken cancellationToken = default);

    /// <summary>One event with its content and deliveries; 404 when it does not exist or the caller may not read it.</summary>
    Task<OperationResult<OutboxEventDetailDto>> GetAsync(Guid eventId, CancellationToken cancellationToken = default);

    /// <summary>Retries a Failed delivery now with its attempts reset; 404 as <see cref="GetAsync"/>, 403 without <c>events.retry</c>, 409 when it is not Failed.</summary>
    Task<OperationResult<OutboxEventDetailDto>> RetryAsync(Guid eventId, Guid deliveryId, CancellationToken cancellationToken = default);

    /// <summary>Dismisses a Failed delivery (the event may then be Delivered); the same refusals as <see cref="RetryAsync"/>.</summary>
    Task<OperationResult<OutboxEventDetailDto>> DismissAsync(Guid eventId, Guid deliveryId, CancellationToken cancellationToken = default);
}