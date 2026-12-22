using GroundUp.Core.Models;
using GroundUp.Core.Results;

namespace GroundUp.Audit.Core;

/// <summary>
/// The audit log (GU-39): manual entries for business actions, a record's history, and the log for an Audit log page.
/// Entries for audited records are written from their events (<c>AddGroundUpAudit(a =&gt; a.Record&lt;TDto&gt;())</c>).
/// </summary>
public interface IAuditService
{
    /// <summary>
    /// Records a business action that is not a record change ("changed the project key from WS to WEB"). It is published
    /// as an event: inside a unit of work it is stored with the change and written only if the change is; the who, when
    /// and correlation ID are the request's.
    /// </summary>
    /// <param name="action">A short stable name (<c>project.key-changed</c>).</param>
    /// <param name="record">The record it is about.</param>
    /// <param name="description">A sentence, without the person ("changed the project key from WS to WEB").</param>
    /// <param name="details">Values to keep with it (written as JSON), or null.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task LogAsync(string action, AuditRecord record, string description, object? details = null, CancellationToken cancellationToken = default);

    /// <summary>One record's entries, oldest first. No access check: the caller has checked the person may read the record.</summary>
    Task<OperationResult<PaginatedData<AuditEntryDto>>> HistoryAsync(string recordType, string recordId, FilterParams filter, CancellationToken cancellationToken = default);

    /// <summary>
    /// A page of the log, newest first unless sorted, with the entries <c>audit.read</c> allows: at the system every
    /// entry, at an organization its own, else none (an empty page).
    /// </summary>
    Task<OperationResult<PaginatedData<AuditEntryDto>>> ListAsync(FilterParams filter, CancellationToken cancellationToken = default);
}