using GroundUp.Auth.Services.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Scopes;
using GroundUp.Services;

namespace ProjectTracker.Api.Services;

/// <summary>
/// The sample's workspaces, one scope of its Workspace level each (GU-105). Shows how an application
/// keeps access in step with its own scopes through <see cref="IScopeLifecycleService"/>: only a member
/// of the tenant (or a System Admin) creates a workspace, the creator becomes its Workspace Admin, and
/// deleting it removes its memberships, roles and policies, and its setting values, first.
/// </summary>
public class WorkspaceService : BaseService
{
    private readonly IBaseRepository<WorkspaceDto> _repository;
    private readonly IScopeLifecycleService _lifecycle;
    private readonly ICurrentUser _currentUser;
    private readonly ITenantContext _tenantContext;
    private readonly IScopeLevelRegistry _levels;
    private readonly ISettingsService _settings;

    public WorkspaceService(
        IBaseRepository<WorkspaceDto> repository,
        IEventBus eventBus,
        IServiceProvider serviceProvider,
        IScopeLifecycleService lifecycle,
        ICurrentUser currentUser,
        ITenantContext tenantContext,
        IScopeLevelRegistry levels,
        ISettingsService settings)
        : base(eventBus, serviceProvider)
    {
        _settings = settings;
        _repository = repository;
        _lifecycle = lifecycle;
        _currentUser = currentUser;
        _tenantContext = tenantContext;
        _levels = levels;
    }

    public Task<OperationResult<PaginatedData<WorkspaceDto>>> GetAllAsync(
        FilterParams filterParams, CancellationToken ct = default)
        => _repository.GetAllAsync(filterParams, ct);

    public Task<OperationResult<WorkspaceDto>> GetByIdAsync(
        Guid id, CancellationToken ct = default)
        => _repository.GetByIdAsync(id, ct);

    public async Task<OperationResult<WorkspaceDto>> AddAsync(
        WorkspaceDto dto, CancellationToken ct = default)
    {
        var error = await ValidateAsync(dto, ct);
        if (error is not null) return error;

        // Who may create comes first: nothing is saved for someone outside the tenant
        var tenant = await ScopeAsync(ScopeLevelKeys.Tenant, _tenantContext.TenantId, ct);
        var workspaceLevel = await _levels.GetAsync(WorkspaceScopeHierarchy.Key, ct);
        if (tenant is null || workspaceLevel is null)
            return OperationResult<WorkspaceDto>.Fail("A tenant must be selected to create a workspace.", 403, GroundUp.Core.ErrorCodes.TenantRequired);

        var allowed = await _lifecycle.CanCreateUnderAsync(tenant.Value, _currentUser.UserId, ct);
        if (!allowed.Success)
            return allowed.AsFailure<WorkspaceDto>();

        var result = await _repository.AddAsync(dto, ct);
        if (!result.Success || result.Data is null)
            return result;

        // The workspace and its access live in different contexts: undo the save if access fails
        var access = await _lifecycle.OnScopeCreatedAsync(new ScopeRef(workspaceLevel.Id, result.Data.Id), _currentUser.UserId, ct);
        if (!access.Success)
        {
            await _repository.DeleteAsync(result.Data.Id, ct);
            return access.AsFailure<WorkspaceDto>();
        }

        await PublishEventSafelyAsync(new EntityCreatedEvent<WorkspaceDto> { Entity = result.Data }, ct);
        return result;
    }

    public async Task<OperationResult<WorkspaceDto>> UpdateAsync(
        Guid id, WorkspaceDto dto, CancellationToken ct = default)
    {
        var error = await ValidateAsync(dto, ct);
        if (error is not null) return error;

        var result = await _repository.UpdateAsync(id, dto, ct);
        if (result.Success)
            await PublishEventSafelyAsync(new EntityUpdatedEvent<WorkspaceDto> { Entity = result.Data! }, ct);
        return result;
    }

    public async Task<OperationResult> DeleteAsync(
        Guid id, CancellationToken ct = default)
    {
        // Only a workspace of the current tenant (the repository's tenant filter)
        var existing = await _repository.GetByIdAsync(id, ct);
        if (!existing.Success)
            return existing.AsFailure();

        // Its access data goes first; if that is refused the workspace stays
        var workspaceLevel = await _levels.GetAsync(WorkspaceScopeHierarchy.Key, ct);
        if (workspaceLevel is not null)
        {
            var scope = new ScopeRef(workspaceLevel.Id, id);
            var access = await _lifecycle.OnScopeDeletedAsync(scope, ct);
            if (!access.Success)
                return access;

            // And its setting values (GU-91): the settings module keeps its own data
            var values = await _settings.DeleteValuesForScopeAsync(scope, ct);
            if (!values.Success)
                return values;
        }

        var result = await _repository.DeleteAsync(id, ct);
        if (result.Success)
            await PublishEventSafelyAsync(new EntityDeletedEvent<WorkspaceDto> { EntityId = id }, ct);
        return result;
    }

    private async Task<ScopeRef?> ScopeAsync(string levelKey, Guid scopeId, CancellationToken ct)
        => scopeId != Guid.Empty && await _levels.GetAsync(levelKey, ct) is { } level
            ? new ScopeRef(level.Id, scopeId)
            : null;
}
