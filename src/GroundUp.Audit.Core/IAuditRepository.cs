using GroundUp.Core.Models;
using GroundUp.Core.Security;

namespace GroundUp.Audit.Core;

/// <summary>
/// The audit log's storage (GU-39), implemented by the data project (<c>GroundUp.Audit.Data.Postgres</c>). Entries are
/// only ever added and, with a retention, deleted when old; never changed.
/// </summary>
public interface IAuditRepository
{
    /// <summary>Adds the entry; false (and nothing written) when an entry for its event exists, so a redelivery adds nothing.</summary>
    Task<bool> AddAsync(AuditEntryDto entry, CancellationToken cancellationToken = default);

    /// <summary>One record's entries, oldest first (then by event id), paged.</summary>
    Task<PaginatedData<AuditEntryDto>> HistoryAsync(string recordType, string recordId, FilterParams filter, CancellationToken cancellationToken = default);

    /// <summary>
    /// A page of entries, newest first unless sorted, filtered by <c>recordType</c>, <c>recordId</c>, <c>recordLabel</c>,
    /// <c>action</c>, <c>userId</c>, <c>userName</c>, <c>occurredAt</c> and <c>correlationId</c>; only
    /// <paramref name="tenantId"/>'s when it is set. With <paramref name="visibility"/>, entries of records the reader may
    /// not read are left out (GU-40).
    /// </summary>
    Task<PaginatedData<AuditEntryDto>> ListAsync(
        FilterParams filter, Guid? tenantId, RecordVisibilityQuery? visibility = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// The record types and scopes of the tagged entries of <paramref name="recordTypes"/> (only <paramref name="tenantId"/>'s
    /// when set): what the reader's visibility must be worked out for (GU-40).
    /// </summary>
    Task<IReadOnlyList<(string RecordType, Guid ScopeId)>> TaggedScopesAsync(
        Guid? tenantId, IReadOnlyCollection<string> recordTypes, CancellationToken cancellationToken = default);

    /// <summary>Deletes entries from before <paramref name="before"/>; returns how many.</summary>
    Task<int> DeleteBeforeAsync(DateTime before, CancellationToken cancellationToken = default);
}