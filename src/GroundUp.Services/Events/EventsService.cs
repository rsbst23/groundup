using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Constants;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Security;
using GroundUp.Events.Outbox;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Services.Events;

/// <summary>
/// <see cref="IEventsService"/> over every registered <see cref="IOutboxStore"/> (GU-125). A page across outboxes takes
/// the first rows of each for the page asked for, merges them in the same order and cuts the page out (at most
/// 100 per page, so at most page × 100 rows from each).
/// </summary>
public sealed class EventsService : IEventsService
{
    private static readonly HashSet<string> SortFields = new(StringComparer.OrdinalIgnoreCase) { "occurredAt", "type", "status", "recordLabel" };

    private readonly IEnumerable<IOutboxStore> _stores;
    private readonly IScopeWideAuthorizer _authorizer;
    private readonly IServiceProvider _services;

    /// <summary>Creates the service.</summary>
    public EventsService(IEnumerable<IOutboxStore> stores, IScopeWideAuthorizer authorizer, IServiceProvider services)
    {
        _stores = stores;
        _authorizer = authorizer;
        _services = services;
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<OutboxEventDto>>> ListAsync(FilterParams filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var page = Math.Max(1, filter.PageNumber);
        var size = filter.PageSize;
        var access = await _authorizer.AccessAsync(EventsPermissionKeys.Read, cancellationToken);
        if (!access.Any)
            return OperationResult<PaginatedData<OutboxEventDto>>.Ok(Page([], page, size, 0));

        var rows = new List<OutboxEventDto>();
        var total = 0;
        var tenant = access.All ? null : access.TenantId;
        foreach (var store in _stores)
        {
            var visibility = await VisibilityAsync(store, tenant, cancellationToken);
            var (found, count) = await store.ListAsync(filter, tenant, page * size, visibility, cancellationToken);
            rows.AddRange(found);
            total += count;
        }
        var ordered = Order(rows, filter.SortBy).Skip((page - 1) * size).Take(size).ToList();
        return OperationResult<PaginatedData<OutboxEventDto>>.Ok(Page(ordered, page, size, total));
    }

    /// <inheritdoc />
    public async Task<OperationResult<OutboxEventDetailDto>> GetAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        var access = await _authorizer.AccessAsync(EventsPermissionKeys.Read, cancellationToken);
        var (_, detail) = await FindAsync(eventId, access, cancellationToken);
        return detail is null ? OperationResult<OutboxEventDetailDto>.NotFound() : OperationResult<OutboxEventDetailDto>.Ok(detail);
    }

    /// <inheritdoc />
    public Task<OperationResult<OutboxEventDetailDto>> RetryAsync(Guid eventId, Guid deliveryId, CancellationToken cancellationToken = default)
        => ChangeAsync(eventId, deliveryId, (store, now) => store.RetryAsync(eventId, deliveryId, now, cancellationToken), wake: true, cancellationToken);

    /// <inheritdoc />
    public Task<OperationResult<OutboxEventDetailDto>> DismissAsync(Guid eventId, Guid deliveryId, CancellationToken cancellationToken = default)
        => ChangeAsync(eventId, deliveryId, (store, now) => store.DismissAsync(eventId, deliveryId, now, cancellationToken), wake: false, cancellationToken);

    private async Task<OperationResult<OutboxEventDetailDto>> ChangeAsync(
        Guid eventId, Guid deliveryId, Func<IOutboxStore, DateTime, Task<bool>> change, bool wake, CancellationToken cancellationToken)
    {
        // Someone who may not read the event gets the same 404 as for one that does not exist
        var read = await _authorizer.AccessAsync(EventsPermissionKeys.Read, cancellationToken);
        var (store, detail) = await FindAsync(eventId, read, cancellationToken);
        if (store is null || detail is null || detail.Deliveries.All(d => d.Id != deliveryId))
            return OperationResult<OutboxEventDetailDto>.NotFound();
        var retry = await _authorizer.AccessAsync(EventsPermissionKeys.Retry, cancellationToken);
        if (!retry.Allows(detail.Event.TenantId))
            return OperationResult<OutboxEventDetailDto>.Forbidden();

        var now = (_services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        if (!await change(store, now))
            return OperationResult<OutboxEventDetailDto>.Fail("Only a failed delivery can be retried or dismissed.", 409, ErrorCodes.Conflict);
        if (wake)
            _services.GetService<OutboxSignal>()?.Notify();
        var changed = await store.GetAsync(eventId, cancellationToken);
        return OperationResult<OutboxEventDetailDto>.Ok(changed!);
    }

    private async Task<(IOutboxStore? Store, OutboxEventDetailDto? Detail)> FindAsync(Guid eventId, ScopeWideAccess access, CancellationToken cancellationToken)
    {
        if (!access.Any)
            return (null, null);
        foreach (var store in _stores)
        {
            var detail = await store.GetAsync(eventId, cancellationToken);
            if (detail is not null)
                return access.Allows(detail.Event.TenantId) && await MayReadRecordAsync(detail.Event, cancellationToken) ? (store, detail) : (null, null);
        }
        return (null, null);
    }

    /// <summary>The stores' order again over their merged rows: the sort's known fields, else newest first.</summary>
    /// <summary>
    /// GU-40: the reader's visibility of the secured records the store's events are about, so the list leaves out those
    /// of records they may not read; null without the security module.
    /// </summary>
    private async Task<RecordVisibilityQuery?> VisibilityAsync(IOutboxStore store, Guid? tenantId, CancellationToken cancellationToken)
    {
        if (_services.GetService<IRecordVisibility>() is not { } visibility)
            return null;
        var tagged = await store.TaggedScopesAsync(tenantId, visibility.SecuredRecordTypes, cancellationToken);
        return await RecordVisibilityQuery.ForAsync(visibility, tagged, cancellationToken);
    }

    /// <summary>GU-40: an event of a record the reader may not read is not found.</summary>
    private async Task<bool> MayReadRecordAsync(OutboxEventDto @event, CancellationToken cancellationToken)
    {
        if (@event.AccessScopeId is not Guid scope || @event.RecordType is null || _services.GetService<IRecordVisibility>() is not { } visibility
            || !visibility.SecuredRecordTypes.Contains(@event.RecordType))
            return true;
        var query = await RecordVisibilityQuery.ForAsync(visibility, [(@event.RecordType, scope)], cancellationToken);
        return query!.Allows(@event.RecordType, scope, @event.AccessKey);
    }

    private static IEnumerable<OutboxEventDto> Order(List<OutboxEventDto> rows, string? sortBy)
    {
        var columns = (sortBy ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(c => c.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(p => p.Length > 0 && SortFields.Contains(p[0]))
            .Select(p => (Field: p[0], Descending: p.Length > 1 && p[1].Equals("desc", StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (columns.Count == 0)
            columns.Add(("occurredAt", true));

        IOrderedEnumerable<OutboxEventDto>? ordered = null;
        foreach (var (field, descending) in columns)
        {
            Func<OutboxEventDto, IComparable?> key = field.ToLowerInvariant() switch
            {
                "type" => e => e.Type,
                "status" => e => (int)e.Status,
                "recordlabel" => e => e.RecordLabel,
                _ => e => e.OccurredAt,
            };
            ordered = ordered is null
                ? (descending ? rows.OrderByDescending(key) : rows.OrderBy(key))
                : (descending ? ordered.ThenByDescending(key) : ordered.ThenBy(key));
        }
        return ordered!;
    }

    private static PaginatedData<OutboxEventDto> Page(List<OutboxEventDto> items, int page, int size, int total)
        => new() { Items = items, PageNumber = page, PageSize = size, TotalRecords = total };
}