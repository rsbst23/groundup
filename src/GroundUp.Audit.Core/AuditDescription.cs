namespace GroundUp.Audit.Core;

/// <summary>What an audited event means as an entry (GU-39): <c>audit.Event&lt;TEvent&gt;(e =&gt; new AuditDescription(...))</c>.</summary>
/// <param name="Action">What happened, a short stable name (<c>member.removed</c>).</param>
/// <param name="Record">The record it is about, or null.</param>
/// <param name="Description">A sentence ("removed Erin from Web Store").</param>
/// <param name="Details">Values to keep with it (written as JSON), or null.</param>
public sealed record AuditDescription(string Action, AuditRecord? Record, string Description, object? Details = null);