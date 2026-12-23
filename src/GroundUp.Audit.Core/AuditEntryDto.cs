using System.Text.Json;

namespace GroundUp.Audit.Core;

/// <summary>
/// One entry of the audit log (GU-39): who did what to which record, when, from which request, and the values. Written
/// once per event (the event id is unique).
/// </summary>
/// <param name="Id">The entry's id.</param>
/// <param name="EventId">The event it was written from.</param>
/// <param name="TenantId">The organization, or null for the system's own.</param>
/// <param name="UserId">Who, or null.</param>
/// <param name="UserName">Their name at the time, or null.</param>
/// <param name="OccurredAt">When (UTC).</param>
/// <param name="CorrelationId">The correlation ID of the request.</param>
/// <param name="RecordType">The kind of record, or null.</param>
/// <param name="RecordId">The record's id, or null.</param>
/// <param name="RecordLabel">The record's label at the time (<c>WEB-12</c>), or null.</param>
/// <param name="Action">What happened (<see cref="AuditActions"/>, or a manual action).</param>
/// <param name="Description">A sentence for a manual or framework entry ("changed the project key from WS to WEB"), or null.</param>
/// <param name="Values">The record (created), its changes as <c>[{ field, oldValue, newValue }]</c> (updated), or a manual entry's details; null when none.</param>
/// <param name="AccessScopeId">The record's scope when it is of a secured type (GU-40), or null; the Audit log hides entries of records the reader may not read.</param>
/// <param name="AccessKey">That record's access key at the time, or null.</param>
public sealed record AuditEntryDto(
    Guid Id,
    Guid EventId,
    Guid? TenantId,
    Guid? UserId,
    string? UserName,
    DateTime OccurredAt,
    string? CorrelationId,
    string? RecordType,
    string? RecordId,
    string? RecordLabel,
    string Action,
    string? Description,
    JsonElement? Values,
    Guid? AccessScopeId = null,
    Guid? AccessKey = null);