using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Events;
using GroundUp.Services;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Api.Repositories;

namespace ProjectTracker.Api.Services;

/// <summary>
/// The caller's stars on projects (GU-122), as Jira's: a personal mark, so only ever the caller's own. Starring needs the
/// project to be one the caller may read (<c>projects.projects.read</c>, as <see cref="ProjectService.GetByIdAsync"/>), so
/// a project they may not see answers the same 404 as one that does not exist. The list leaves out the projects the caller
/// may no longer read; their stars stay, and come back with the access. Removing a star never needs a permission.
/// No events or audit entries: a star is not organization data.
/// </summary>
public sealed class ProjectStarService : BaseService
{
    private readonly IProjectStarRepository _stars;
    private readonly IProjectRepository _projects;
    private readonly ProjectAccess _projectAccess;
    private readonly ICurrentUser _currentUser;
    private readonly TimeProvider _clock;

    public ProjectStarService(
        IProjectStarRepository stars,
        IProjectRepository projects,
        ProjectAccess projectAccess,
        ICurrentUser currentUser,
        TimeProvider clock,
        IEventBus eventBus,
        IServiceProvider serviceProvider)
        : base(eventBus, serviceProvider)
    {
        _stars = stars;
        _projects = projects;
        _projectAccess = projectAccess;
        _currentUser = currentUser;
        _clock = clock;
    }

    /// <summary>The caller's starred projects they may read, oldest star first, with each project's current key and name.</summary>
    public async Task<OperationResult<IReadOnlyList<StarredProjectDto>>> ListAsync(CancellationToken ct = default)
    {
        if (_currentUser.UserId == Guid.Empty)
            return OperationResult<IReadOnlyList<StarredProjectDto>>.Unauthorized();
        var stars = await _stars.ListAsync(_currentUser.UserId, ct);
        if (!stars.Success || stars.Data is null)
            return stars;
        // At most MaxPerPerson checks, one per star
        var readable = new List<StarredProjectDto>(stars.Data.Count);
        foreach (var star in stars.Data)
        {
            if (await _projectAccess.CanAsync(ProjectPermissionKeys.ProjectsRead, star.ProjectId, ct))
                readable.Add(star);
        }
        return OperationResult<IReadOnlyList<StarredProjectDto>>.Ok(readable);
    }

    /// <summary>
    /// Stars the project for the caller. 404 when it does not exist in the organization or the caller may not read it;
    /// an existing star is returned unchanged; past <see cref="ProjectStar.MaxPerPerson"/> stars, 400
    /// <see cref="ProjectTrackerErrorCodes.StarLimitReached"/>.
    /// </summary>
    public async Task<OperationResult<StarredProjectDto>> StarAsync(Guid projectId, CancellationToken ct = default)
    {
        if (_currentUser.UserId == Guid.Empty)
            return OperationResult<StarredProjectDto>.Unauthorized();
        var project = await _projects.GetByIdAsync(projectId, ct);
        if (!project.Success || project.Data is null)
            return OperationResult<StarredProjectDto>.NotFound("This project is no longer available.");
        if (!await _projectAccess.CanAsync(ProjectPermissionKeys.ProjectsRead, projectId, ct))
            return OperationResult<StarredProjectDto>.NotFound("This project is no longer available.");

        var existing = await _stars.FindAsync(_currentUser.UserId, projectId, ct);
        if (!existing.Success)
            return existing.AsFailure<StarredProjectDto>();
        var star = existing.Data;
        if (star is null)
        {
            var count = await _stars.CountAsync(_currentUser.UserId, ct);
            if (!count.Success)
                return count.AsFailure<StarredProjectDto>();
            if (count.Data >= ProjectStar.MaxPerPerson)
                return OperationResult<StarredProjectDto>.FieldFailure(
                    "projectId",
                    $"You can star up to {ProjectStar.MaxPerPerson} projects. Remove a star first.",
                    "StarLimitReached",
                    400,
                    ProjectTrackerErrorCodes.StarLimitReached);
            var added = await _stars.AddAsync(_currentUser.UserId, projectId, _clock.GetUtcNow().UtcDateTime, ct);
            if (!added.Success || added.Data is null)
                return added;
            star = added.Data;
        }

        // The star with the project's key and name, as the list shows it
        return OperationResult<StarredProjectDto>.Ok(new StarredProjectDto
        {
            ProjectId = projectId,
            Key = project.Data.Key ?? string.Empty,
            Name = project.Data.Name,
            StarredAt = star.StarredAt
        });
    }

    /// <summary>Removes the caller's star on the project; no star, or a project that is gone, is not an error.</summary>
    public async Task<OperationResult> UnstarAsync(Guid projectId, CancellationToken ct = default)
    {
        if (_currentUser.UserId == Guid.Empty)
            return OperationResult<bool>.Unauthorized().AsFailure();
        // 200, as the app's other deletes answer
        return await _stars.RemoveAsync(_currentUser.UserId, projectId, ct);
    }
}
