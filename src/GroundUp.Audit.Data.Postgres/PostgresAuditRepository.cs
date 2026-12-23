using System.Text.Json;
using GroundUp.Audit.Core;
using GroundUp.Core.Models;
using GroundUp.Core.Security;
using GroundUp.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace GroundUp.Audit.Data.Postgres;

/// <summary>
/// <see cref="IAuditRepository"/> on Postgres (GU-39). An entry is inserted with <c>ON CONFLICT ("EventId") DO
/// NOTHING</c>, so a redelivered event adds nothing; lists and history go through the framework's list pipeline with a
/// field map, so they filter and sort like every list.
/// </summary>
public sealed class PostgresAuditRepository : IAuditRepository
{
    private static readonly ListQueryOptions<AuditEntry> ListOptions = new()
    {
        Fields = new ListFieldMap<AuditEntry>()
            .SortAndFilter("recordType", e => e.RecordType)
            .Filter("recordId", e => e.RecordId)
            .SortAndFilter("recordLabel", e => e.RecordLabel)
            .SortAndFilter("action", e => e.Action)
            .Filter("userId", e => e.UserId)
            .SortAndFilter("userName", e => e.UserName)
            .SortAndFilter("occurredAt", e => e.OccurredAt)
            .Filter("correlationId", e => e.CorrelationId)
            .Search(e => e.RecordLabel, e => e.Description, e => e.UserName),
        DefaultOrder = q => q.OrderByDescending(e => e.OccurredAt),
        TieBreaker = e => e.Id,
    };

    private static readonly ListQueryOptions<AuditEntry> HistoryOptions = new()
    {
        Fields = ListOptions.Fields,
        DefaultOrder = q => q.OrderBy(e => e.OccurredAt).ThenBy(e => e.EventId),
        TieBreaker = e => e.Id,
    };

    private readonly AuditDbContext _context;

    /// <summary>Creates the repository over the scope's context.</summary>
    public PostgresAuditRepository(AuditDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public async Task<bool> AddAsync(AuditEntryDto entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var id = entry.Id == Guid.Empty ? UUIDNext.Uuid.NewDatabaseFriendly(UUIDNext.Database.PostgreSql) : entry.Id;
        var description = entry.Description is { Length: > AuditEntryConfiguration.MaxDescriptionLength } text
            ? text[..AuditEntryConfiguration.MaxDescriptionLength]
            : entry.Description;
        var parameters = new object[]
        {
            new NpgsqlParameter("id", id),
            new NpgsqlParameter("eventId", entry.EventId),
            Typed("tenantId", entry.TenantId, NpgsqlDbType.Uuid),
            Typed("userId", entry.UserId, NpgsqlDbType.Uuid),
            Typed("userName", entry.UserName, NpgsqlDbType.Text),
            new NpgsqlParameter("occurredAt", NpgsqlDbType.TimestampTz) { Value = DateTime.SpecifyKind(entry.OccurredAt, DateTimeKind.Utc) },
            Typed("correlationId", entry.CorrelationId, NpgsqlDbType.Text),
            Typed("recordType", entry.RecordType, NpgsqlDbType.Text),
            Typed("recordId", entry.RecordId, NpgsqlDbType.Text),
            Typed("recordLabel", entry.RecordLabel, NpgsqlDbType.Text),
            new NpgsqlParameter("action", entry.Action),
            Typed("description", description, NpgsqlDbType.Text),
            Typed("values", entry.Values?.GetRawText(), NpgsqlDbType.Jsonb),
            Typed("accessScopeId", entry.AccessScopeId, NpgsqlDbType.Uuid),
            Typed("accessKey", entry.AccessKey, NpgsqlDbType.Uuid),
        };
        var inserted = await _context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "AuditEntries" ("Id", "EventId", "TenantId", "UserId", "UserName", "OccurredAt", "CorrelationId",
                                        "RecordType", "RecordId", "RecordLabel", "Action", "Description", "Values",
                                        "AccessScopeId", "AccessKey")
            VALUES (@id, @eventId, @tenantId, @userId, @userName, @occurredAt, @correlationId,
                    @recordType, @recordId, @recordLabel, @action, @description, @values, @accessScopeId, @accessKey)
            ON CONFLICT ("EventId") DO NOTHING
            """,
            parameters,
            cancellationToken);
        return inserted > 0;
    }

    /// <inheritdoc />
    public Task<PaginatedData<AuditEntryDto>> HistoryAsync(string recordType, string recordId, FilterParams filter, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recordType);
        ArgumentException.ThrowIfNullOrWhiteSpace(recordId);
        var query = _context.Entries.AsNoTracking().Where(e => e.RecordType == recordType && e.RecordId == recordId);
        return PageAsync(query, filter, HistoryOptions, cancellationToken);
    }

    /// <inheritdoc />
    public Task<PaginatedData<AuditEntryDto>> ListAsync(
        FilterParams filter, Guid? tenantId, RecordVisibilityQuery? visibility = null, CancellationToken cancellationToken = default)
    {
        var query = _context.Entries.AsNoTracking();
        if (tenantId is { } tenant)
            query = query.Where(e => e.TenantId == tenant);
        if (visibility is not null)
            query = query.Where(RecordVisibilityFilter.For<AuditEntry>(
                visibility.SecuredRecordTypes, visibility.Visibilities, e => e.RecordType, e => e.AccessScopeId, e => e.AccessKey));
        return PageAsync(query, filter, ListOptions, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<(string RecordType, Guid ScopeId)>> TaggedScopesAsync(
        Guid? tenantId, IReadOnlyCollection<string> recordTypes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recordTypes);
        var types = recordTypes.ToArray();
        var query = _context.Entries.AsNoTracking()
            .Where(e => e.AccessScopeId != null && e.RecordType != null && types.Contains(e.RecordType));
        if (tenantId is { } tenant)
            query = query.Where(e => e.TenantId == tenant);
        var rows = await query.Select(e => new { e.RecordType, e.AccessScopeId }).Distinct().ToListAsync(cancellationToken);
        return rows.Select(r => (r.RecordType!, r.AccessScopeId!.Value)).ToList();
    }

    /// <inheritdoc />
    public Task<int> DeleteBeforeAsync(DateTime before, CancellationToken cancellationToken = default)
    {
        var cutoff = DateTime.SpecifyKind(before, DateTimeKind.Utc);
        return _context.Entries.Where(e => e.OccurredAt < cutoff).ExecuteDeleteAsync(cancellationToken);
    }

    private static async Task<PaginatedData<AuditEntryDto>> PageAsync(
        IQueryable<AuditEntry> query, FilterParams filter, ListQueryOptions<AuditEntry> options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        query = query.ApplyListFilters(filter, options);
        var total = await query.CountAsync(cancellationToken);
        var page = Math.Max(1, filter.PageNumber);
        var rows = await query.ApplyListOrder(filter.SortBy, options)
            .Skip((page - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .ToListAsync(cancellationToken);
        return new PaginatedData<AuditEntryDto>
        {
            Items = rows.Select(ToDto).ToList(),
            PageNumber = page,
            PageSize = filter.PageSize,
            TotalRecords = total,
        };
    }

    private static AuditEntryDto ToDto(AuditEntry e)
    {
        JsonElement? values = null;
        if (e.Values is not null)
        {
            using var document = JsonDocument.Parse(e.Values);
            values = document.RootElement.Clone();
        }
        return new AuditEntryDto(e.Id, e.EventId, e.TenantId, e.UserId, e.UserName, DateTime.SpecifyKind(e.OccurredAt, DateTimeKind.Utc),
            e.CorrelationId, e.RecordType, e.RecordId, e.RecordLabel, e.Action, e.Description, values, e.AccessScopeId, e.AccessKey);
    }

    private static NpgsqlParameter Typed(string name, object? value, NpgsqlDbType type)
        => new(name, type) { Value = value ?? DBNull.Value };
}
