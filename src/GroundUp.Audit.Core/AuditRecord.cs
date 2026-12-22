namespace GroundUp.Audit.Core;

/// <summary>The record an audit entry is about (GU-39).</summary>
/// <param name="Type">The kind of record, as the events name it (<c>Issue</c>, <c>Project</c>).</param>
/// <param name="Id">Its id, or null.</param>
/// <param name="Label">A label people know it by at the time (<c>WEB-12</c>), or null.</param>
public sealed record AuditRecord(string Type, string? Id, string? Label);