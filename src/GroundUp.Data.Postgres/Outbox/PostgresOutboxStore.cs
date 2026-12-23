using System.Data;
using System.Data.Common;
using System.Text.Json;
using GroundUp.Core.Models;
using GroundUp.Core.Security;
using GroundUp.Repositories;
using GroundUp.Events.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;

namespace GroundUp.Data.Postgres.Outbox;

/// <summary>
/// The outbox of one database context on Postgres (GU-125). It writes with SQL through the context's connection, never
/// through the change tracker, so storing an event saves nothing else the context holds. Inside the context's
/// transaction the event is written in it; outside one, in a transaction of its own on a separate context. Workers
/// take deliveries with <c>FOR UPDATE SKIP LOCKED</c>, so two never take the same one.
/// </summary>
/// <typeparam name="TContext">The database context whose tables these are.</typeparam>
public sealed class PostgresOutboxStore<TContext> : IOutboxStore where TContext : DbContext
{
    private readonly TContext _context;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Lazy<Tables> _tables;

    /// <summary>Creates the store over the scope's context.</summary>
    /// <param name="context">The scope's context (the one repositories and the unit of work use).</param>
    /// <param name="scopeFactory">For writing outside a transaction on a context of its own.</param>
    /// <param name="isDefault">Whether events published outside a transaction go here.</param>
    public PostgresOutboxStore(TContext context, IServiceScopeFactory scopeFactory, bool isDefault)
    {
        _context = context;
        _scopeFactory = scopeFactory;
        IsDefault = isDefault;
        _tables = new Lazy<Tables>(() => Tables.Of(_context));
    }

    /// <inheritdoc />
    public string Module => _tables.Value.Module;

    /// <inheritdoc />
    public bool IsDefault { get; }

    /// <inheritdoc />
    public async Task WriteAsync(OutboxEventRecord @event, IReadOnlyList<string> listeners, DateTime now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(@event);
        ArgumentNullException.ThrowIfNull(listeners);
        if (_context.Database.CurrentTransaction is not null)
        {
            await InsertAsync(_context, @event, listeners, now, cancellationToken);
            return;
        }

        // Outside a transaction: a context of its own, so nothing this one tracks is touched, and one transaction for
        // the event and its deliveries
        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await InsertAsync(context, @event, listeners, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<OutboxClaim>> ClaimAsync(int max, DateTime now, DateTime lockedUntil, CancellationToken cancellationToken = default)
    {
        var t = _tables.Value;
        var sql = $"""
            WITH due AS (
                SELECT d."Id" FROM {t.Deliveries} d
                WHERE d."Status" = 0 AND d."NextAttemptAt" <= @now AND (d."LockedUntil" IS NULL OR d."LockedUntil" < @now)
                ORDER BY d."NextAttemptAt"
                LIMIT @max
                FOR UPDATE SKIP LOCKED)
            UPDATE {t.Deliveries} d SET "LockedUntil" = @until
            FROM due, {t.Events} e
            WHERE d."Id" = due."Id" AND e."Id" = d."EventId"
            RETURNING d."Id", d."EventId", d."Listener", d."Attempts", e."Type", e."TenantId", e."UserId",
                      e."CorrelationId", e."TraceParent", e."Content"::text, e."UserName", e."OccurredAt",
                      e."AccessScopeId", e."AccessKey"
            """;
        var claims = new List<OutboxClaim>();
        await WithCommandAsync(_context, sql, async command =>
        {
            Add(command, "now", now);
            Add(command, "until", lockedUntil);
            Add(command, "max", max);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                claims.Add(new OutboxClaim(
                    reader.GetGuid(0),
                    reader.GetGuid(1),
                    reader.GetString(2),
                    reader.GetInt32(3),
                    reader.GetString(4),
                    reader.IsDBNull(5) ? null : reader.GetGuid(5),
                    reader.IsDBNull(6) ? null : reader.GetGuid(6),
                    reader.IsDBNull(7) ? null : reader.GetString(7),
                    reader.IsDBNull(8) ? null : reader.GetString(8),
                    reader.GetString(9),
                    reader.IsDBNull(10) ? null : reader.GetString(10),
                    DateTime.SpecifyKind(reader.GetDateTime(11), DateTimeKind.Utc),
                    reader.IsDBNull(12) ? null : reader.GetGuid(12),
                    reader.IsDBNull(13) ? null : reader.GetGuid(13)));
            }
        }, cancellationToken);
        return claims;
    }

    /// <inheritdoc />
    public Task RecordDeliveredAsync(Guid deliveryId, DateTime now, CancellationToken cancellationToken = default)
    {
        var t = _tables.Value;
        var sql = $"""
            UPDATE {t.Deliveries} SET "Status" = 1, "DeliveredAt" = @now, "LockedUntil" = NULL WHERE "Id" = @id;
            {EventStatusSql(t)}
            """;
        return ExecuteAsync(sql, command =>
        {
            Add(command, "id", deliveryId);
            Add(command, "now", now);
        }, cancellationToken);
    }

    /// <inheritdoc />
    public Task RecordFailedAttemptAsync(Guid deliveryId, int attempts, string error, DateTime? nextAttemptAt, DateTime now, CancellationToken cancellationToken = default)
    {
        var t = _tables.Value;
        var sql = $"""
            UPDATE {t.Deliveries}
            SET "Attempts" = @attempts, "LastError" = @error, "LockedUntil" = NULL,
                "Status" = CASE WHEN @next IS NULL THEN 2 ELSE 0 END,
                "NextAttemptAt" = COALESCE(@next, "NextAttemptAt")
            WHERE "Id" = @id;
            {EventStatusSql(t)}
            """;
        return ExecuteAsync(sql, command =>
        {
            Add(command, "id", deliveryId);
            Add(command, "attempts", attempts);
            Add(command, "error", error.Length <= OutboxModel.MaxErrorLength ? error : error[..OutboxModel.MaxErrorLength]);
            Add(command, "next", nextAttemptAt, NpgsqlDbType.TimestampTz);
            Add(command, "now", now);
        }, cancellationToken);
    }

    /// <inheritdoc />
    public Task ReleaseAsync(Guid deliveryId, CancellationToken cancellationToken = default)
        => ExecuteAsync($"""UPDATE {_tables.Value.Deliveries} SET "LockedUntil" = NULL WHERE "Id" = @id""",
            command => Add(command, "id", deliveryId), cancellationToken);

    /// <summary>The Events list's fields (the same names the events service sorts by when it merges outboxes).</summary>
    private static readonly ListQueryOptions<OutboxEvent> ListOptions = new()
    {
        Fields = new ListFieldMap<OutboxEvent>()
            .SortAndFilter("type", e => e.Type)
            .SortAndFilter("status", e => e.Status)
            .Filter("recordType", e => e.RecordType)
            .Filter("recordId", e => e.RecordId)
            .SortAndFilter("recordLabel", e => e.RecordLabel)
            .SortAndFilter("occurredAt", e => e.OccurredAt)
            .Filter("correlationId", e => e.CorrelationId)
            .Filter("userId", e => e.UserId)
            .Search(e => e.RecordLabel, e => e.Type),
        DefaultOrder = q => q.OrderByDescending(e => e.OccurredAt),
        TieBreaker = e => e.Id,
    };

    /// <inheritdoc />
    public async Task<(IReadOnlyList<OutboxEventDto> Rows, int Total)> ListAsync(
        FilterParams filter, Guid? tenantId, int take, RecordVisibilityQuery? visibility = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = _context.Set<OutboxEvent>().AsNoTracking();
        if (tenantId is { } tenant)
            query = query.Where(e => e.TenantId == tenant);
        if (visibility is not null)
            query = query.Where(RecordVisibilityFilter.For<OutboxEvent>(
                visibility.SecuredRecordTypes, visibility.Visibilities, e => e.RecordType, e => e.AccessScopeId, e => e.AccessKey));
        query = query.ApplyListFilters(filter, ListOptions);
        var total = await query.CountAsync(cancellationToken);
        var module = Module;
        var rows = await query.ApplyListOrder(filter.SortBy, ListOptions)
            .Take(Math.Max(0, take))
            .Select(e => new OutboxEventDto(
                e.Id, module, e.Type, e.TenantId, e.UserId, e.CorrelationId, e.OccurredAt, e.RecordType, e.RecordId,
                e.RecordLabel, e.Status, e.CompletedAt, e.Deliveries.Count, e.Deliveries.Sum(d => d.Attempts), e.UserName,
                e.AccessScopeId, e.AccessKey))
            .ToListAsync(cancellationToken);
        return (rows, total);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<(string RecordType, Guid ScopeId)>> TaggedScopesAsync(
        Guid? tenantId, IReadOnlyCollection<string> recordTypes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recordTypes);
        var types = recordTypes.ToArray();
        var query = _context.Set<OutboxEvent>().AsNoTracking()
            .Where(e => e.AccessScopeId != null && e.RecordType != null && types.Contains(e.RecordType));
        if (tenantId is { } tenant)
            query = query.Where(e => e.TenantId == tenant);
        var rows = await query.Select(e => new { e.RecordType, e.AccessScopeId }).Distinct().ToListAsync(cancellationToken);
        return rows.Select(r => (r.RecordType!, r.AccessScopeId!.Value)).ToList();
    }

    /// <inheritdoc />
    public async Task<OutboxEventDetailDto?> GetAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        var found = await _context.Set<OutboxEvent>().AsNoTracking()
            .Include(e => e.Deliveries)
            .SingleOrDefaultAsync(e => e.Id == eventId, cancellationToken);
        if (found is null)
            return null;
        using var content = JsonDocument.Parse(found.Content);
        return new OutboxEventDetailDto(
            new OutboxEventDto(found.Id, Module, found.Type, found.TenantId, found.UserId, found.CorrelationId, found.OccurredAt,
                found.RecordType, found.RecordId, found.RecordLabel, found.Status, found.CompletedAt,
                found.Deliveries.Count, found.Deliveries.Sum(d => d.Attempts), found.UserName, found.AccessScopeId, found.AccessKey),
            content.RootElement.Clone(),
            found.Deliveries
                .OrderBy(d => d.Listener, StringComparer.Ordinal)
                .Select(d => new OutboxDeliveryDto(d.Id, d.Listener, d.Status, d.Attempts, d.NextAttemptAt, d.LastError, d.DeliveredAt))
                .ToList());
    }

    /// <inheritdoc />
    public Task<bool> RetryAsync(Guid eventId, Guid deliveryId, DateTime now, CancellationToken cancellationToken = default)
        => ChangeFailedAsync(
            $"""UPDATE {_tables.Value.Deliveries} SET "Status" = 0, "Attempts" = 0, "NextAttemptAt" = @now, "LockedUntil" = NULL WHERE "Id" = @id AND "EventId" = @event AND "Status" = 2""",
            eventId, deliveryId, now, cancellationToken);

    /// <inheritdoc />
    public Task<bool> DismissAsync(Guid eventId, Guid deliveryId, DateTime now, CancellationToken cancellationToken = default)
        => ChangeFailedAsync(
            $"""UPDATE {_tables.Value.Deliveries} SET "Status" = 3, "LockedUntil" = NULL WHERE "Id" = @id AND "EventId" = @event AND "Status" = 2""",
            eventId, deliveryId, now, cancellationToken);

    /// <summary>Runs <paramref name="sql"/> on a Failed delivery, then brings its event's status up to date.</summary>
    private async Task<bool> ChangeFailedAsync(string sql, Guid eventId, Guid deliveryId, DateTime now, CancellationToken cancellationToken)
    {
        var changed = 0;
        await WithCommandAsync(_context, sql, async command =>
        {
            Add(command, "id", deliveryId);
            Add(command, "event", eventId);
            Add(command, "now", now);
            changed = await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken);
        if (changed == 0)
            return false;
        await ExecuteAsync(EventStatusSql(_tables.Value), command =>
        {
            Add(command, "id", deliveryId);
            Add(command, "now", now);
        }, cancellationToken);
        return true;
    }

    /// <inheritdoc />
    public async Task<int> DeleteDeliveredBeforeAsync(DateTime before, CancellationToken cancellationToken = default)
    {
        var deleted = 0;
        await WithCommandAsync(_context,
            $"""DELETE FROM {_tables.Value.Events} WHERE "Status" = 1 AND "CompletedAt" < @before""",
            async command =>
            {
                Add(command, "before", before);
                deleted = await command.ExecuteNonQueryAsync(cancellationToken);
            },
            cancellationToken);
        return deleted;
    }

    /// <summary>
    /// The event's status from its deliveries (the one of <c>@id</c>): Failed when one is Failed, Delivered when all are
    /// Delivered or Dismissed, else Waiting; <c>CompletedAt</c> is set when it becomes Delivered.
    /// </summary>
    private static string EventStatusSql(Tables t) => $"""
        UPDATE {t.Events} e
        SET "Status" = s.status,
            "CompletedAt" = CASE WHEN s.status = 1 THEN COALESCE(e."CompletedAt", @now) ELSE NULL END
        FROM (SELECT d."EventId",
                     CASE WHEN bool_or(d."Status" = 2) THEN 2
                          WHEN bool_and(d."Status" IN (1, 3)) THEN 1
                          ELSE 0 END AS status
              FROM {t.Deliveries} d
              WHERE d."EventId" = (SELECT "EventId" FROM {t.Deliveries} WHERE "Id" = @id)
              GROUP BY d."EventId") s
        WHERE e."Id" = s."EventId";
        """;

    private static async Task InsertAsync(DbContext context, OutboxEventRecord e, IReadOnlyList<string> listeners, DateTime now, CancellationToken cancellationToken)
    {
        var t = Tables.Of(context);
        var delivered = listeners.Count == 0;
        await WithCommandAsync(context, $"""
            INSERT INTO {t.Events} ("Id", "Type", "TenantId", "UserId", "UserName", "CorrelationId", "TraceParent", "OccurredAt",
                                    "RecordType", "RecordId", "RecordLabel", "Content", "Status", "CompletedAt",
                                    "AccessScopeId", "AccessKey")
            VALUES (@id, @type, @tenant, @user, @userName, @correlation, @trace, @occurred, @recordType, @recordId, @recordLabel,
                    @content, @status, @completed, @accessScope, @accessKey)
            """, async command =>
        {
            Add(command, "id", e.EventId);
            Add(command, "type", e.Type);
            Add(command, "tenant", e.TenantId, NpgsqlDbType.Uuid);
            Add(command, "user", e.UserId, NpgsqlDbType.Uuid);
            Add(command, "userName", e.UserName, NpgsqlDbType.Text);
            Add(command, "correlation", e.CorrelationId, NpgsqlDbType.Text);
            Add(command, "trace", e.TraceParent, NpgsqlDbType.Text);
            Add(command, "occurred", e.OccurredAt);
            Add(command, "recordType", e.RecordType, NpgsqlDbType.Text);
            Add(command, "recordId", e.RecordId, NpgsqlDbType.Text);
            Add(command, "recordLabel", e.RecordLabel, NpgsqlDbType.Text);
            command.Parameters.Add(new NpgsqlParameter("content", NpgsqlDbType.Jsonb) { Value = e.Content });
            Add(command, "status", delivered ? (int)OutboxEventStatus.Delivered : (int)OutboxEventStatus.Waiting);
            Add(command, "completed", delivered ? now : null, NpgsqlDbType.TimestampTz);
            Add(command, "accessScope", e.AccessScopeId, NpgsqlDbType.Uuid);
            Add(command, "accessKey", e.AccessKey, NpgsqlDbType.Uuid);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken);

        foreach (var listener in listeners)
        {
            await WithCommandAsync(context, $"""
                INSERT INTO {t.Deliveries} ("Id", "EventId", "Listener", "Status", "Attempts", "NextAttemptAt")
                VALUES (@id, @event, @listener, 0, 0, @now)
                """, async command =>
            {
                Add(command, "id", UUIDNext.Uuid.NewDatabaseFriendly(UUIDNext.Database.PostgreSql));
                Add(command, "event", e.EventId);
                Add(command, "listener", listener);
                Add(command, "now", now);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }, cancellationToken);
        }
    }

    private Task ExecuteAsync(string sql, Action<DbCommand> parameters, CancellationToken cancellationToken)
        => WithCommandAsync(_context, sql, async command =>
        {
            parameters(command);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken);

    /// <summary>Runs a command on the context's connection, in its transaction when one is open.</summary>
    private static async Task WithCommandAsync(DbContext context, string sql, Func<DbCommand, Task> run, CancellationToken cancellationToken)
    {
        var database = context.Database;
        var wasOpen = database.GetDbConnection().State == ConnectionState.Open;
        if (!wasOpen)
            await database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = database.GetDbConnection().CreateCommand();
            command.CommandText = sql;
            command.Transaction = database.CurrentTransaction?.GetDbTransaction();
            await run(command);
        }
        finally
        {
            if (!wasOpen)
                await database.CloseConnectionAsync();
        }
    }

    /// <summary>A parameter; a value that may be null names its type, so Postgres knows it (<c>@next IS NULL</c>).</summary>
    private static void Add(DbCommand command, string name, object? value, NpgsqlDbType? type = null)
    {
        var parameter = new NpgsqlParameter
        {
            ParameterName = name,
            Value = value switch
            {
                null => DBNull.Value,
                DateTime time => DateTime.SpecifyKind(time, DateTimeKind.Utc),
                _ => value,
            },
        };
        if (type is { } named)
            parameter.NpgsqlDbType = named;
        else if (value is DateTime)
            parameter.NpgsqlDbType = NpgsqlDbType.TimestampTz;
        command.Parameters.Add(parameter);
    }

    /// <summary>The quoted table names from the context's model, and the module they are named after.</summary>
    private sealed record Tables(string Events, string Deliveries, string Module)
    {
        public static Tables Of(DbContext context)
        {
            var events = context.Model.FindEntityType(typeof(OutboxEvent))
                         ?? throw new InvalidOperationException($"{context.GetType().Name} has no outbox: call OutboxModel.Apply in OnModelCreating.");
            var deliveries = context.Model.FindEntityType(typeof(OutboxDelivery))!;
            var eventsTable = events.GetTableName()!;
            return new Tables(
                Quote(events.GetSchema(), eventsTable),
                Quote(deliveries.GetSchema(), deliveries.GetTableName()!),
                eventsTable.EndsWith("OutboxEvents", StringComparison.Ordinal) ? eventsTable[..^"OutboxEvents".Length] : eventsTable);
        }

        private static string Quote(string? schema, string table)
            => schema is null ? $"\"{table}\"" : $"\"{schema}\".\"{table}\"";
    }
}
