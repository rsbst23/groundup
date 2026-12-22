using GroundUp.Core.Models;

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
    /// <paramref name="tenantId"/>'s when it is set.
    /// </summary>
    Task<PaginatedData<AuditEntryDto>> ListAsync(FilterParams filter, Guid? tenantId, CancellationToken cancellationToken = default);

    /// <summary>Deletes entries from before <paramref name="before"/>; returns how many.</summary>
    Task<int> DeleteBeforeAsync(DateTime before, CancellationToken cancellationToken = default);
}