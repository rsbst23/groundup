using GroundUp.Audit.Core;
using GroundUp.Auth.Core;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Roles;
using GroundUp.Auth.Services.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Api.Repositories;
using ProjectTracker.Api.Scopes;
using GroundUp.Services;

namespace ProjectTracker.Api.Services;

/// <summary>
/// Project Tracker's projects, one scope of its Project level each (GU-105, GU-113). The service is the
/// security boundary: creating needs <c>projects.projects.create</c> in the organization; reading,
/// changing and deleting need their keys at the project (or <c>auth.scopes.delegate</c> in the
/// organization, which could grant them anyway, as the project level does not inherit roles). Someone who
/// may not even read a project gets the same 404 as for one that does not exist. The service keeps access
/// in step with its own scopes through <see cref="IScopeLifecycleService"/>: the creator becomes the
/// project's Project Admin, and deleting it removes its memberships, roles and policies, and its setting
/// values, first.
/// </summary>
public class ProjectService : BaseService
{
    private readonly IProjectRepository _repository;
    private readonly IScopeLifecycleService _lifecycle;
    private readonly IScopeChainService _chains;
    private readonly IScopeDirectoryService _directory;
    private readonly IScopeAccessService _access;
    private readonly IBuiltInRoleResolver _builtInRoles;
    private readonly IPermissionService _permissions;
    private readonly ProjectAccess _projectAccess;
    private readonly ICurrentUser _currentUser;
    private readonly ITenantContext _tenantContext;
    private readonly IScopeLevelRegistry _levels;
    private readonly ISettingsService _settings;
    private readonly IProjectTrackerUnitOfWork _unitOfWork;
    private readonly IAuditService _audit;

    public ProjectService(
        IProjectRepository repository,
        IEventBus eventBus,
        IServiceProvider serviceProvider,
        IScopeLifecycleService lifecycle,
        IScopeChainService chains,
        IScopeDirectoryService directory,
        IScopeAccessService access,
        IBuiltInRoleResolver builtInRoles,
        IPermissionService permissions,
        ProjectAccess projectAccess,
        ICurrentUser currentUser,
        ITenantContext tenantContext,
        IScopeLevelRegistry levels,
        ISettingsService settings,
        IProjectTrackerUnitOfWork unitOfWork,
        IAuditService audit)
        : base(eventBus, serviceProvider)
    {
        _settings = settings;
        _unitOfWork = unitOfWork;
        _audit = audit;
        _repository = repository;
        _lifecycle = lifecycle;
        _chains = chains;
        _directory = directory;
        _access = access;
        _builtInRoles = builtInRoles;
        _permissions = permissions;
        _projectAccess = projectAccess;
        _currentUser = currentUser;
        _tenantContext = tenantContext;
        _levels = levels;
    }

    /// <summary>
    /// A page of the projects the caller may open (GU-113): every project for someone who may manage below
    /// the organization, else those they are a member of and those their organization membership opens
    /// through the project's implicit role. Searched by name or key, ordered by name.
    /// </summary>
    public async Task<OperationResult<PaginatedData<ProjectDto>>> GetAllAsync(
        FilterParams filterParams, CancellationToken ct = default)
    {
        var tenant = await ScopeAsync(ScopeLevelKeys.Tenant, _tenantContext.TenantId, ct);
        if (tenant is null)
            return OperationResult<PaginatedData<ProjectDto>>.Fail("A tenant must be selected to list projects.", 403, GroundUp.Core.ErrorCodes.TenantRequired);
        var children = await _directory.ListChildrenAsync(ScopeLevelKeys.Tenant, tenant.Value.ScopeId, ProjectScopeHierarchy.Key, filterParams, null, ct);
        if (!children.Success || children.Data is null)
            return children.AsFailure<PaginatedData<ProjectDto>>();
        var ids = children.Data.Items.Select(i => i.ScopeId).ToList();
        var items = new List<ProjectDto>();
        if (ids.Count > 0)
        {
            // The page's rows in one query, then in the directory's order
            var rows = await _repository.GetAllAsync(
                new FilterParams { PageSize = ids.Count, MultiValueFilters = new() { [nameof(ProjectDto.Id)] = ids.Select(i => i.ToString()).ToList() } }, ct);
            if (!rows.Success || rows.Data is null)
                return rows.AsFailure<PaginatedData<ProjectDto>>();
            var byId = rows.Data.Items.ToDictionary(p => p.Id);
            items = ids.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
        }

        return OperationResult<PaginatedData<ProjectDto>>.Ok(new PaginatedData<ProjectDto>
        {
            Items = items,
            PageNumber = children.Data.PageNumber,
            PageSize = children.Data.PageSize,
            TotalRecords = children.Data.TotalRecords
        });
    }

    /// <summary>One project; <c>404</c> when it does not exist, is in another organization, or the caller may not read it.</summary>
    public async Task<OperationResult<ProjectDto>> GetByIdAsync(
        Guid id, CancellationToken ct = default)
    {
        var existing = await _repository.GetByIdAsync(id, ct);
        if (!existing.Success || existing.Data is null)
            return existing;
        return await _projectAccess.CanAsync(ProjectPermissionKeys.ProjectsRead, id, ct)
            ? existing
            : OperationResult<ProjectDto>.NotFound();
    }

    public async Task<OperationResult<ProjectDto>> AddAsync(
        ProjectDto dto, CancellationToken ct = default)
    {
        // Who may create comes first: nothing is saved for someone outside the tenant or without the key
        var tenant = await ScopeAsync(ScopeLevelKeys.Tenant, _tenantContext.TenantId, ct);
        var projectLevel = await _levels.GetAsync(ProjectScopeHierarchy.Key, ct);
        if (tenant is null || projectLevel is null)
            return OperationResult<ProjectDto>.Fail("A tenant must be selected to create a project.", 403, GroundUp.Core.ErrorCodes.TenantRequired);
        var allowed = await _lifecycle.CanCreateUnderAsync(tenant.Value, _currentUser.UserId, ct);
        if (!allowed.Success)
            return allowed.AsFailure<ProjectDto>();
        if (!await _permissions.HasPermissionAtScopeAsync(_currentUser.UserId, ProjectPermissionKeys.ProjectsCreate, tenant.Value, ct))
            return ProjectAccess.Refusal<ProjectDto>(ProjectPermissionKeys.ProjectsCreate);
        // GU-117: the key as stored (upper case); left out, the name's suggestion
        dto.Key = ProjectKeys.Normalize(dto.Key) ?? await FreeKeyAsync(dto.Name, ct);
        var level = dto.AccessLevel ??= ProjectAccessLevel.Private;
        var error = await ValidateAsync(dto, ct);
        if (error is not null) return error;
        if (await NameTakenAsync(dto.Name, null, ct))
            return NameTaken(dto.Name);
        if (await KeyTakenAsync(dto.Key, ct))
            return KeyTaken(dto.Key);
        var result = await _repository.AddAsync(dto, ct);
        // The unique indexes are the only ones a new project can hit: someone took the name or key meanwhile
        if (!result.Success && result.StatusCode == 409)
            return await NameTakenAsync(dto.Name, null, ct) ? NameTaken(dto.Name) : KeyTaken(dto.Key);
        if (!result.Success || result.Data is null)
            return result;
        // The project and its access live in different contexts: undo the save if access fails
        var scope = new ScopeRef(projectLevel.Id, result.Data.Id);
        var access = await _lifecycle.OnScopeCreatedAsync(scope, _currentUser.UserId, ct);
        if (!access.Success)
        {
            await _repository.DeleteAsync(result.Data.Id, ct);
            return access.AsFailure<ProjectDto>();
        }
        // The creator is its Project Admin now, so they may set who else in the organization can open it
        var applied = await ApplyAccessLevelAsync(result.Data.Id, level, ct);
        if (!applied.Success)
        {
            await _lifecycle.OnScopeDeletedAsync(scope, ct);
            await _repository.DeleteAsync(result.Data.Id, ct);
            return applied.AsFailure<ProjectDto>();
        }
        await PublishEventSafelyAsync(new EntityCreatedEvent<ProjectDto> { Entity = result.Data, RecordLabel = result.Data.Key }, ct);
        return result;
    }

    public async Task<OperationResult<ProjectDto>> UpdateAsync(
        Guid id, ProjectDto dto, CancellationToken ct = default)
    {
        var existing = await _repository.GetByIdAsync(id, ct);
        if (!existing.Success || existing.Data is null)
            return existing;
        var denied = await _projectAccess.DeniedAsync<ProjectDto>(ProjectPermissionKeys.ProjectsUpdate, ProjectPermissionKeys.ProjectsRead, id, ct);
        if (denied is not null)
            return denied;
        // A key may change (GU-113): the old one keeps working in addresses and stays the project's. Left out, it stays
        var keyBefore = existing.Data.Key;
        dto.Key = ProjectKeys.Normalize(dto.Key) ?? keyBefore;
        // Left out, the access level stays
        var before = existing.Data.AccessLevel ?? ProjectAccessLevel.Private;
        var level = dto.AccessLevel ??= before;
        var error = await ValidateAsync(dto, ct);
        if (error is not null) return error;
        if (await NameTakenAsync(dto.Name, id, ct))
            return NameTaken(dto.Name);
        var keyChanged = !string.Equals(dto.Key, keyBefore, StringComparison.Ordinal);
        if (keyChanged && await _repository.KeyTakenAsync(dto.Key!, id, ct))
            return KeyTaken(dto.Key);
        // A changed level goes first: if the framework refuses it, nothing else changes (GU-113)
        if (level != before)
        {
            var applied = await ApplyAccessLevelAsync(id, level, ct);
            if (!applied.Success)
                return applied.AsFailure<ProjectDto>();
        }
        // GU-125, GU-39: the project, its event with the changed fields and, for a new key, the audit entry, in one
        // transaction (the access level above is auth's data, changed first and put back if this fails)
        var previous = existing.Data;
        var result = await SaveAndPublishAsync(
            _unitOfWork,
            async c =>
            {
                var saved = await _repository.UpdateAsync(id, dto, c);
                if (saved.Success && keyChanged)
                {
                    await _audit.LogAsync(
                        "project.key-changed",
                        new AuditRecord("Project", id.ToString(), dto.Key),
                        $"changed the project key from {keyBefore} to {dto.Key}",
                        new { oldKey = keyBefore, newKey = dto.Key },
                        c);
                }
                return saved;
            },
            updated => new EntityUpdatedEvent<ProjectDto>
            {
                Entity = updated,
                Changes = EntityChanges.Between(previous, updated),
                RecordLabel = updated.Key,
            },
            ct);
        if (!result.Success && level != before)
            await ApplyAccessLevelAsync(id, before, ct);
        if (!result.Success && result.StatusCode == 409)
            return await NameTakenAsync(dto.Name, id, ct) ? NameTaken(dto.Name) : KeyTaken(dto.Key);
        if (result.Success)
        {
            // The scope chain (name, key) is cached for 15 minutes: the header and the sidebar show the change at once
            if (keyChanged || !string.Equals(dto.Name, existing.Data.Name, StringComparison.Ordinal))
            {
                var projectLevel = await _levels.GetAsync(ProjectScopeHierarchy.Key, ct);
                if (projectLevel is not null)
                    _chains.Evict(new ScopeRef(projectLevel.Id, id));
            }
        }

        return result;
    }

    public async Task<OperationResult> DeleteAsync(
        Guid id, CancellationToken ct = default)
    {
        // Only a project of the current tenant (the repository's tenant filter)
        var existing = await _repository.GetByIdAsync(id, ct);
        if (!existing.Success)
            return existing.AsFailure();
        var denied = await _projectAccess.DeniedAsync<ProjectDto>(ProjectPermissionKeys.ProjectsDelete, ProjectPermissionKeys.ProjectsRead, id, ct);
        if (denied is not null)
            return denied.AsFailure();
        // Its access data goes first; if that is refused the project stays
        var projectLevel = await _levels.GetAsync(ProjectScopeHierarchy.Key, ct);
        if (projectLevel is not null)
        {
            var scope = new ScopeRef(projectLevel.Id, id);
            var access = await _lifecycle.OnScopeDeletedAsync(scope, ct);
            if (!access.Success)
                return access;

            // And its setting values (GU-91): the settings module keeps its own data
            var values = await _settings.DeleteValuesForScopeAsync(scope, ct);
            if (!values.Success)
                return values;
        }

        // The project and its event together (its scope and settings, auth's and the settings module's data, went first)
        return await SaveAndPublishAsync(
            _unitOfWork,
            c => _repository.DeleteAsync(id, c),
            () => new EntityDeletedEvent<ProjectDto> { EntityId = id, RecordLabel = existing.Data?.Key },
            ct);
    }

    /// <summary>
    /// A free key for a project named <paramref name="name"/> in the current organization (GU-117): the
    /// name's suggestion, made unique with 2, 3, … The New project form shows it and lets the person change it.
    /// </summary>
    public async Task<OperationResult<string>> SuggestKeyAsync(string? name, CancellationToken ct = default)
        => OperationResult<string>.Ok(await FreeKeyAsync(name, ct));

    private async Task<string> FreeKeyAsync(string? name, CancellationToken ct)
    {
        var baseKey = ProjectKeys.Suggest(name);
        // One query for the keys that could collide, current or old: those starting with the base (shortened for a number)
        var prefix = baseKey[..Math.Min(baseKey.Length, ProjectKeys.MaxLength - 3)];
        var taken = (await _repository.KeysStartingWithAsync(prefix, ct)).ToHashSet(StringComparer.Ordinal);
        return ProjectKeys.FirstFree(baseKey, taken);
    }

    private Task<bool> KeyTakenAsync(string? key, CancellationToken ct)
        => key is null ? Task.FromResult(false) : _repository.KeyTakenAsync(key, null, ct);

    private static OperationResult<ProjectDto> KeyTaken(string? key)
        => OperationResult<ProjectDto>.FieldFailure("key", $"Another project of this organization has the key {key}.", "KeyTaken", 409, ProjectTrackerErrorCodes.KeyTaken);

    private static OperationResult<ProjectDto> NameTaken(string name)
        => OperationResult<ProjectDto>.FieldFailure("name", $"Another project of this organization is named {name}.", "NameTaken", 409, ProjectTrackerErrorCodes.NameTaken);

    /// <summary>Whether another project of the organization has this name, ignoring case.</summary>
    private async Task<bool> NameTakenAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        var page = await _repository.GetAllAsync(
            new FilterParams { PageSize = 100, ContainsFilters = new() { [nameof(ProjectDto.Name)] = name.Trim() } }, ct);
        return (page.Data?.Items ?? []).Any(p => p.Id != exceptId && string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Makes the access level what the organization's members hold in the project (GU-113): Private none,
    /// Limited a Project Viewer, Open a Project Member, as the project's implicit role (GU-116). Needs the
    /// right to give that role to everyone in the project, which a Project Admin or an organization
    /// administrator has; the framework's refusal is returned as it is.
    /// </summary>
    private async Task<OperationResult> ApplyAccessLevelAsync(Guid projectId, ProjectAccessLevel level, CancellationToken ct)
    {
        Guid? roleId = null;
        var name = level switch
        {
            ProjectAccessLevel.Limited => ProjectTrackerBuiltInRoles.ViewerName,
            ProjectAccessLevel.Open => ProjectTrackerBuiltInRoles.MemberName,
            _ => null
        };
        if (name is not null)
        {
            var found = await _builtInRoles.FindRoleIdAsync(name, ct);
            if (!found.Success)
                return OperationResult.Fail($"The role {name} does not exist; it is created when the application starts.", 500);
            roleId = found.Data;
        }

        var set = await _access.SetImplicitRoleAsync(ProjectScopeHierarchy.Key, projectId, roleId, ct);
        return set.Success ? OperationResult.Ok() : set.AsFailure();
    }

    private async Task<ScopeRef?> ScopeAsync(string levelKey, Guid scopeId, CancellationToken ct)
        => scopeId != Guid.Empty && await _levels.GetAsync(levelKey, ct) is { } level
            ? new ScopeRef(level.Id, scopeId)
            : null;
}
