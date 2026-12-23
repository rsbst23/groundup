namespace GroundUp.Core.Security;

/// <summary>
/// Where a secured record sat when an event about it was published (GU-40, gap Q1): its scope and its access key. Stored
/// with the event and with its audit entry, so the Events page and the Audit log can hide what the reader may not read.
/// </summary>
/// <param name="ScopeId">The record's scope.</param>
/// <param name="AccessKey">Its access key: its container's id, its own id, or null.</param>
public sealed record RecordAccessTag(Guid ScopeId, Guid? AccessKey);
