using GroundUp.Core.Results;
using GroundUp.Events;
using GroundUp.Services;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Api.Repositories;

namespace ProjectTracker.Api.Services;

/// <summary>
/// A project's areas (GU-40): the tree, create, rename, move and delete, and their security boundary. Anyone who may
/// read the project's issues sees the tree (with, per area, whether they may create issues in it); changing it needs
/// <c>projects.projects.update</c> at the project, the permission of the project's settings (<see cref="ProjectAccess"/>).
/// Who may see the issues of an area is set by its grants (<c>/api/access-grants</c>), not here.
/// </summary>
public sealed class AreaService : BaseService
{
    private readonly IAreaRepository _areas;
    private readonly IIssueRepository _issues;
    private readonly IProjectRepository _projects;
    private readonly ProjectAccess _projectAccess;

    public AreaService(
        IAreaRepository areas,
        IIssueRepository issues,
        IProjectRepository projects,
        ProjectAccess projectAccess,
        IEventBus eventBus,
        IServiceProvider serviceProvider)
        : base(eventBus, serviceProvider)
    {
        _areas = areas;
        _issues = issues;
        _projects = projects;
        _projectAccess = projectAccess;
    }

    /// <summary>The project's areas, parents before their children; 404 as the issues list for someone who may not read them.</summary>
    public async Task<OperationResult<IReadOnlyList<AreaDto>>> ListAsync(Guid projectId, CancellationToken ct = default)
    {
        var project = await _projects.GetByIdAsync(projectId, ct);
        if (!project.Success)
            return project.AsFailure<IReadOnlyList<AreaDto>>();
        if (!await _projectAccess.CanAsync(ProjectPermissionKeys.IssuesRead, projectId, ct))
            return OperationResult<IReadOnlyList<AreaDto>>.NotFound();

        var areas = await _areas.ListAsync(projectId, ct);
        if (!areas.Success || areas.Data is null || areas.Data.Count == 0)
            return areas;
        var allowed = await _issues.AreasAllowedAsync(ProjectPermissionKeys.IssuesCreate, projectId, areas.Data.Select(a => a.Id).ToList(), ct);
        if (!allowed.Success || allowed.Data is null)
            return allowed.AsFailure<IReadOnlyList<AreaDto>>();
        var mayAdd = allowed.Data.ToHashSet();
        foreach (var area in areas.Data)
            area.MayAddIssues = mayAdd.Contains(area.Id);
        return areas;
    }

    /// <summary>Creates an area at the top of the project or inside <see cref="AreaDto.ParentId"/>, last unless an order is given. 201.</summary>
    public async Task<OperationResult<AreaDto>> CreateAsync(Guid projectId, AreaDto dto, CancellationToken ct = default)
    {
        var denied = await DeniedAsync(projectId, ct);
        if (denied is not null)
            return denied;

        var area = new AreaDto { ProjectId = projectId, ParentId = dto.ParentId, Name = dto.Name?.Trim() ?? string.Empty, Order = dto.Order };
        var error = await ValidateAsync(area, ct);
        if (error is not null)
            return error;
        if (area.ParentId is Guid parent && await _areas.FindAsync(projectId, parent, ct) is null)
            return ParentFailure("The parent area is not in this project.");
        if (await _areas.NameTakenAsync(projectId, area.ParentId, area.Name, null, ct))
            return NameTaken();
        area.Order ??= await _areas.NextOrderAsync(projectId, area.ParentId, ct);
        return await _areas.AddAsync(area, ct);
    }

    /// <summary>
    /// Renames, reorders or moves an area (with everything inside it). Its issues follow the grants of its new place at
    /// once. A move under itself or one of its own areas is refused.
    /// </summary>
    public async Task<OperationResult<AreaDto>> UpdateAsync(Guid projectId, Guid areaId, AreaDto dto, CancellationToken ct = default)
    {
        var denied = await DeniedAsync(projectId, ct);
        if (denied is not null)
            return denied;
        var current = await _areas.FindAsync(projectId, areaId, ct);
        if (current is null)
            return OperationResult<AreaDto>.NotFound();

        var area = new AreaDto { Id = areaId, ProjectId = projectId, ParentId = dto.ParentId, Name = dto.Name?.Trim() ?? string.Empty, Order = dto.Order };
        var error = await ValidateAsync(area, ct);
        if (error is not null)
            return error;
        var moved = area.ParentId != current.ParentId;
        if (moved && area.ParentId is Guid parent)
        {
            if (await _areas.FindAsync(projectId, parent, ct) is null)
                return ParentFailure("The parent area is not in this project.");
            if ((await _areas.ChainAsync(projectId, parent, ct)).Contains(areaId))
                return ParentFailure("An area cannot move inside itself or one of its own areas.");
        }

        if (await _areas.NameTakenAsync(projectId, area.ParentId, area.Name, areaId, ct))
            return NameTaken();
        area.Order ??= moved ? await _areas.NextOrderAsync(projectId, area.ParentId, ct) : current.Order;
        return await _areas.UpdateAsync(areaId, area, ct);
    }

    /// <summary>Deletes an empty area and its grants; 409 while issues or areas are inside it.</summary>
    public async Task<OperationResult> DeleteAsync(Guid projectId, Guid areaId, CancellationToken ct = default)
    {
        var denied = await DeniedAsync(projectId, ct);
        if (denied is not null)
            return denied.AsFailure();
        if (await _areas.FindAsync(projectId, areaId, ct) is null)
            return OperationResult.NotFound();
        if (await _areas.HasChildrenAsync(areaId, ct))
            return OperationResult.Fail("Move or delete the areas inside it first.", 409, ProjectTrackerErrorCodes.AreaNotEmpty);
        if (await _areas.HasIssuesAsync(areaId, ct))
            return OperationResult.Fail("Move its issues to another area first.", 409, ProjectTrackerErrorCodes.AreaNotEmpty);
        return await _areas.DeleteAsync(areaId, ct);
    }

    /// <summary>Null when the caller may change the project's areas; else 404 for a project they may not see, 403 for one they may.</summary>
    private async Task<OperationResult<AreaDto>?> DeniedAsync(Guid projectId, CancellationToken ct)
    {
        var project = await _projects.GetByIdAsync(projectId, ct);
        if (!project.Success)
            return project.AsFailure<AreaDto>();
        return await _projectAccess.DeniedAsync<AreaDto>(ProjectPermissionKeys.ProjectsUpdate, ProjectPermissionKeys.ProjectsRead, projectId, ct);
    }

    private static OperationResult<AreaDto> ParentFailure(string message)
        => OperationResult<AreaDto>.FieldFailure("parentId", message, "InvalidParent");

    private static OperationResult<AreaDto> NameTaken()
        => OperationResult<AreaDto>.FieldFailure("name", "Another area here has this name.", "NameTaken", 409, ProjectTrackerErrorCodes.AreaNameTaken);
}
