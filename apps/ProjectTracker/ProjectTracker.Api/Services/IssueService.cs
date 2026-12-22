using GroundUp.Audit.Core;
using GroundUp.Auth.Services.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Events;
using GroundUp.Services;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Api.Repositories;

namespace ProjectTracker.Api.Services;

/// <summary>
/// The issues of Project Tracker's projects (GU-92), and their security boundary. Every check is made at the
/// issue's own project, whatever scope the request names (G9): <c>projects.issues.read</c> to see a project's
/// issues or one issue, <c>create</c>, <c>update</c> and <c>delete</c> to change them, each also passing with
/// <c>auth.scopes.delegate</c> in the organization (<see cref="ProjectAccess"/>). Someone who may not read gets
/// the same 404 as for an issue that does not exist. The assignee must be an Active explicit member of the
/// project; the reporter is the person who creates the issue.
/// </summary>
public sealed class IssueService : BaseService
{
    private readonly IIssueRepository _repository;
    private readonly IProjectRepository _projects;
    private readonly ProjectAccess _projectAccess;
    private readonly IScopePeopleService _people;
    private readonly ICurrentUser _currentUser;
    private readonly IProjectTrackerUnitOfWork _unitOfWork;
    private readonly IAuditService _audit;

    public IssueService(
        IIssueRepository repository,
        IProjectRepository projects,
        IEventBus eventBus,
        IServiceProvider serviceProvider,
        ProjectAccess projectAccess,
        IScopePeopleService people,
        ICurrentUser currentUser,
        IProjectTrackerUnitOfWork unitOfWork,
        IAuditService audit)
        : base(eventBus, serviceProvider)
    {
        _repository = repository;
        _projects = projects;
        _projectAccess = projectAccess;
        _people = people;
        _currentUser = currentUser;
        _unitOfWork = unitOfWork;
        _audit = audit;
    }

    /// <summary>A page of a project's issues; 404 when the project does not exist or the caller may not read its issues.</summary>
    public async Task<OperationResult<PaginatedData<IssueDto>>> ListAsync(Guid projectId, FilterParams filter, CancellationToken ct = default)
    {
        var project = await _projects.GetByIdAsync(projectId, ct);
        if (!project.Success)
            return project.AsFailure<PaginatedData<IssueDto>>();
        if (!await _projectAccess.CanAsync(ProjectPermissionKeys.IssuesRead, projectId, ct))
            return OperationResult<PaginatedData<IssueDto>>.NotFound();
        return await _repository.ListAsync(projectId, filter, ct);
    }

    /// <summary>The most people one list across projects may name (GU-92D).</summary>
    public const int MaxAssignees = 20;

    /// <summary>
    /// A page of the current organization's issues assigned to the people in <c>assigneeId</c> (GU-92D), from
    /// every project whose issues the caller may read; other projects' issues are left out of the rows and the
    /// total. Anyone's issues may be asked for. An empty value (Unassigned) may go with people: it adds the
    /// unassigned issues of the projects that hold those people's issues, never the whole organization's.
    /// 400 <see cref="ProjectTrackerErrorCodes.AssigneeRequired"/> with no person, only Unassigned, more than
    /// <see cref="MaxAssignees"/> values, or a value that is not an id.
    /// </summary>
    public async Task<OperationResult<PaginatedData<IssueDto>>> ListAcrossAsync(FilterParams filter, CancellationToken ct = default)
    {
        var people = AssigneesOf(filter);
        if (people is null)
            return OperationResult<PaginatedData<IssueDto>>.FieldFailure(
                "assigneeId",
                $"Name between 1 and {MaxAssignees} assignees by id; Unassigned may only go with them.",
                "AssigneeRequired",
                400,
                ProjectTrackerErrorCodes.AssigneeRequired);
        var candidates = await _repository.ProjectsWithIssuesOfAsync(people, ct);
        if (!candidates.Success || candidates.Data is null)
            return candidates.AsFailure<PaginatedData<IssueDto>>();
        // Only the projects that hold these people's issues are checked, so the cost follows them, not the organization
        var allowed = new List<Guid>();
        foreach (var projectId in candidates.Data)
        {
            if (await _projectAccess.CanAsync(ProjectPermissionKeys.IssuesRead, projectId, ct))
                allowed.Add(projectId);
        }
        if (allowed.Count == 0)
            return OperationResult<PaginatedData<IssueDto>>.Ok(new PaginatedData<IssueDto>
            {
                Items = [],
                PageNumber = filter.PageNumber,
                PageSize = filter.PageSize,
                TotalRecords = 0
            });
        return await _repository.ListAcrossAsync(allowed, filter, ct);
    }

    /// <summary>
    /// The people named under <c>assigneeId</c> in <c>filters</c> and <c>multiValueFilters</c> (the key in any
    /// casing, as the field map matches it), or null when the request is not allowed: no person, more than
    /// <see cref="MaxAssignees"/> values, or a value neither an id nor empty.
    /// </summary>
    private static List<Guid>? AssigneesOf(FilterParams filter)
    {
        var values = new List<string>();
        foreach (var (field, value) in filter.Filters)
        {
            if (string.Equals(field, "assigneeId", StringComparison.OrdinalIgnoreCase))
                values.Add(value);
        }
        foreach (var (field, list) in filter.MultiValueFilters)
        {
            if (string.Equals(field, "assigneeId", StringComparison.OrdinalIgnoreCase))
                values.AddRange(list);
        }
        if (values.Count > MaxAssignees)
            return null;
        var people = new List<Guid>();
        foreach (var value in values)
        {
            if (string.IsNullOrWhiteSpace(value))
                continue;
            if (!Guid.TryParse(value, out var id))
                return null;
            if (!people.Contains(id))
                people.Add(id);
        }
        return people.Count == 0 ? null : people;
    }

    /// <summary>One issue by its key, <c>WEB-12</c>, <c>web-12</c> or with an old project key; it carries the current key.</summary>
    public async Task<OperationResult<IssueDto>> GetAsync(string key, CancellationToken ct = default)
    {
        if (!IssueKeys.TryParse(key, out var projectKey, out var number))
            return OperationResult<IssueDto>.NotFound();
        var found = await _repository.FindByKeyAsync(projectKey, number, ct);
        if (!found.Success || found.Data is null)
            return found;
        return await _projectAccess.CanAsync(ProjectPermissionKeys.IssuesRead, found.Data.ProjectId, ct)
            ? found
            : OperationResult<IssueDto>.NotFound();
    }

    /// <summary>
    /// An issue's history from the audit log (GU-39), oldest first: who created it and every change, with the old and new
    /// values. 404 as <see cref="GetAsync"/> for an issue that does not exist or that the caller may not read.
    /// </summary>
    public async Task<OperationResult<PaginatedData<AuditEntryDto>>> HistoryAsync(string key, FilterParams filter, CancellationToken ct = default)
    {
        var issue = await GetAsync(key, ct);
        if (!issue.Success || issue.Data is null)
            return issue.AsFailure<PaginatedData<AuditEntryDto>>();
        return await _audit.HistoryAsync("Issue", issue.Data.Id.ToString(), filter, ct);
    }

    /// <summary>
    /// Creates an issue in the project with its next number. Type, status and priority default to Task, To Do and
    /// Medium; the reporter is the caller. 201 with the issue.
    /// </summary>
    public async Task<OperationResult<IssueDto>> CreateAsync(Guid projectId, IssueDto dto, CancellationToken ct = default)
    {
        var project = await _projects.GetByIdAsync(projectId, ct);
        if (!project.Success)
            return project.AsFailure<IssueDto>();
        var denied = await _projectAccess.DeniedAsync<IssueDto>(ProjectPermissionKeys.IssuesCreate, ProjectPermissionKeys.IssuesRead, projectId, ct);
        if (denied is not null)
            return denied;

        var issue = Editable(dto, new IssueDto
        {
            ProjectId = projectId,
            Type = IssueType.Task,
            Status = IssueStatus.ToDo,
            Priority = IssuePriority.Medium,
            ReporterId = _currentUser.UserId,
            ReporterName = NameOfCaller()
        });
        var error = await ValidateAsync(issue, ct);
        if (error is not null)
            return error;
        var assignee = await AssigneeNameAsync(projectId, issue.AssigneeId, ct);
        if (!assignee.Success)
            return assignee.AsFailure<IssueDto>();
        issue.AssigneeName = assignee.Data;

        // GU-125: the issue and its event in one transaction
        return await SaveAndPublishAsync(
            _unitOfWork,
            c => _repository.AddAsync(issue, c),
            created => new EntityCreatedEvent<IssueDto> { Entity = created, RecordLabel = created.Key },
            ct);
    }

    /// <summary>
    /// Changes an issue's title, description, type, status, priority, assignee, estimate, story points, due date
    /// and flag. Type, status and priority left out stay; the reporter and the number never change.
    /// </summary>
    public async Task<OperationResult<IssueDto>> UpdateAsync(string key, IssueDto dto, CancellationToken ct = default)
    {
        var existing = await GetAsync(key, ct);
        if (!existing.Success || existing.Data is null)
            return existing;
        var current = existing.Data;
        var denied = await _projectAccess.DeniedAsync<IssueDto>(ProjectPermissionKeys.IssuesUpdate, ProjectPermissionKeys.IssuesRead, current.ProjectId, ct);
        if (denied is not null)
            return denied;

        var issue = Editable(dto, Copy(current));
        var error = await ValidateAsync(issue, ct);
        if (error is not null)
            return error;
        // The name is taken when someone is assigned; an assignee who stays keeps the name they had (D3)
        if (issue.AssigneeId != current.AssigneeId)
        {
            var assignee = await AssigneeNameAsync(current.ProjectId, issue.AssigneeId, ct);
            if (!assignee.Success)
                return assignee.AsFailure<IssueDto>();
            issue.AssigneeName = assignee.Data;
        }

        // GU-125: the change and its event, with the changed fields, in one transaction
        return await SaveAndPublishAsync(
            _unitOfWork,
            c => _repository.UpdateAsync(current.Id, issue, c),
            updated => new EntityUpdatedEvent<IssueDto>
            {
                Entity = updated,
                Changes = EntityChanges.Between(current, updated),
                RecordLabel = updated.Key,
            },
            ct);
    }

    /// <summary>Deletes an issue (soft delete: it is hidden everywhere and its number stays used).</summary>
    public async Task<OperationResult> DeleteAsync(string key, CancellationToken ct = default)
    {
        var existing = await GetAsync(key, ct);
        if (!existing.Success || existing.Data is null)
            return existing.AsFailure();
        var denied = await _projectAccess.DeniedAsync<IssueDto>(ProjectPermissionKeys.IssuesDelete, ProjectPermissionKeys.IssuesRead, existing.Data.ProjectId, ct);
        if (denied is not null)
            return denied.AsFailure();

        var deleted = existing.Data;
        return await SaveAndPublishAsync(
            _unitOfWork,
            c => _repository.DeleteAsync(deleted.Id, c),
            () => new EntityDeletedEvent<IssueDto> { EntityId = deleted.Id, RecordLabel = deleted.Key },
            ct);
    }

    /// <summary>The fields a request may set, copied from <paramref name="request"/> onto <paramref name="issue"/>.</summary>
    private static IssueDto Editable(IssueDto request, IssueDto issue)
    {
        issue.Title = request.Title?.Trim() ?? string.Empty;
        issue.Description = request.Description;
        issue.Type = request.Type ?? issue.Type;
        issue.Status = request.Status ?? issue.Status;
        issue.Priority = request.Priority ?? issue.Priority;
        issue.AssigneeId = request.AssigneeId == Guid.Empty ? null : request.AssigneeId;
        issue.EstimateHours = request.EstimateHours;
        issue.StoryPoints = request.StoryPoints;
        issue.DueDate = request.DueDate;
        issue.IsFlagged = request.IsFlagged;
        return issue;
    }

    private static IssueDto Copy(IssueDto issue) => new()
    {
        Id = issue.Id,
        ProjectId = issue.ProjectId,
        Number = issue.Number,
        Key = issue.Key,
        Type = issue.Type,
        Status = issue.Status,
        Priority = issue.Priority,
        AssigneeId = issue.AssigneeId,
        AssigneeName = issue.AssigneeName,
        ReporterId = issue.ReporterId,
        ReporterName = issue.ReporterName,
        CreatedAt = issue.CreatedAt,
        UpdatedAt = issue.UpdatedAt
    };

    /// <summary>
    /// The assignee's name, or null for no assignee. 400 with the field error on <c>assigneeId</c> when the person
    /// is not an Active explicit member of the project (D3).
    /// </summary>
    private async Task<OperationResult<string?>> AssigneeNameAsync(Guid projectId, Guid? assigneeId, CancellationToken ct)
    {
        if (assigneeId is null)
            return OperationResult<string?>.Ok(null);
        var scope = await _projectAccess.ScopeOfAsync(projectId, ct);
        if (scope is null)
            return OperationResult<string?>.Fail("The Project level is not registered.", 500);
        var person = await _people.FindAsync(scope.Value, assigneeId.Value, ct);
        if (!person.Success)
            return person.AsFailure<string?>();
        return person.Data is null
            ? OperationResult<string?>.FieldFailure("assigneeId", "Only a member of the project can be assigned. Add them on the project's Members page first.", "NotAMember")
            : OperationResult<string?>.Ok(person.Data.DisplayName);
    }

    /// <summary>The caller's display name, else their email's part before <c>@</c>, so the email itself is never shown.</summary>
    private string NameOfCaller()
    {
        if (!string.IsNullOrWhiteSpace(_currentUser.DisplayName))
            return _currentUser.DisplayName.Trim();
        var email = _currentUser.Email ?? string.Empty;
        var at = email.IndexOf('@');
        var local = at > 0 ? email[..at] : email;
        return string.IsNullOrWhiteSpace(local) ? "Unknown" : local;
    }
}
