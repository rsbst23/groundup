using System.Text.Json;
using GroundUp.Audit.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Constants;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Security;
using GroundUp.Events;
using GroundUp.Events.Outbox;

namespace GroundUp.Audit;

/// <summary><see cref="IAuditService"/> (GU-39).</summary>
public sealed class AuditService : IAuditService
{
    private readonly IAuditRepository _repository;
    private readonly IEventBus _events;
    private readonly IScopeWideAuthorizer _authorizer;
    private readonly IRecordVisibility? _visibility;

    /// <summary>Creates the service.</summary>
    public AuditService(IAuditRepository repository, IEventBus events, IScopeWideAuthorizer authorizer, IRecordVisibility? visibility = null)
    {
        _repository = repository;
        _events = events;
        _authorizer = authorizer;
        _visibility = visibility;
    }

    /// <inheritdoc />
    public Task LogAsync(string action, AuditRecord record, string description, object? details = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentNullException.ThrowIfNull(record);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        return _events.PublishAsync(new AuditEntryRequestedEvent
        {
            Action = action,
            Description = description,
            RecordType = record.Type,
            RecordId = record.Id,
            RecordLabel = record.Label,
            Details = details is null ? null : details as JsonElement? ?? JsonSerializer.SerializeToElement(details, details.GetType(), EventJson.Options),
        }, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<AuditEntryDto>>> HistoryAsync(string recordType, string recordId, FilterParams filter, CancellationToken cancellationToken = default)
        => OperationResult<PaginatedData<AuditEntryDto>>.Ok(await _repository.HistoryAsync(recordType, recordId, filter, cancellationToken));

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<AuditEntryDto>>> ListAsync(FilterParams filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var access = await _authorizer.AccessAsync(AuditPermissionKeys.Read, cancellationToken);
        if (!access.Any)
        {
            return OperationResult<PaginatedData<AuditEntryDto>>.Ok(new PaginatedData<AuditEntryDto>
            {
                Items = [],
                PageNumber = Math.Max(1, filter.PageNumber),
                PageSize = filter.PageSize,
                TotalRecords = 0,
            });
        }
        // GU-40: entries of records the reader may not read are left out
        var tenant = access.All ? null : access.TenantId;
        RecordVisibilityQuery? visibility = null;
        if (_visibility is not null)
        {
            var tagged = await _repository.TaggedScopesAsync(tenant, _visibility.SecuredRecordTypes, cancellationToken);
            visibility = await RecordVisibilityQuery.ForAsync(_visibility, tagged, cancellationToken);
        }

        return OperationResult<PaginatedData<AuditEntryDto>>.Ok(await _repository.ListAsync(filter, tenant, visibility, cancellationToken));
    }
}