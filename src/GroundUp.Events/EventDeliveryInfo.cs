namespace GroundUp.Events;

/// <summary>The event a listener is handling, as it was published (GU-39): who, where, when, and the request it came from.</summary>
/// <param name="EventId">The event's id.</param>
/// <param name="UserId">Who caused it, or null.</param>
/// <param name="UserName">Their name at the time, or null.</param>
/// <param name="TenantId">The organization, or null for a system event.</param>
/// <param name="CorrelationId">The correlation ID of the request or run that published it.</param>
/// <param name="OccurredAt">When it happened (UTC).</param>
/// <param name="Access">Where its record sat, when the record is of a secured type (GU-40), or null.</param>
public sealed record EventDeliveryInfo(
    Guid EventId,
    Guid? UserId,
    string? UserName,
    Guid? TenantId,
    string? CorrelationId,
    DateTime OccurredAt,
    GroundUp.Core.Security.RecordAccessTag? Access = null);