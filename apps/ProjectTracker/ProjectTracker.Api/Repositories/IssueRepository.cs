using System.Linq.Expressions;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Repositories;
using GroundUp.Security.Repositories;
using Microsoft.EntityFrameworkCore;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Mappers;

namespace ProjectTracker.Api.Repositories;

/// <inheritdoc cref="IIssueRepository" />
/// <remarks>
/// GU-40: every read keeps only the issues the person may read by their area's grants, and changes need the area's
/// update or delete permission (<see cref="BaseSecuredRepository{TEntity, TDto}"/>); an issue the person may not read
/// is not found.
/// </remarks>
public sealed class IssueRepository : BaseSecuredRepository<Issue, IssueDto>, IIssueRepository
{
    /// <summary>The row of every read: the mapped fields plus the key from the project's current key.</summary>
    private static readonly Expression<Func<Issue, IssueDto>> Row = i => new IssueDto
    {
        Id = i.Id,
        ProjectId = i.ProjectId,
        Number = i.Number,
        AreaId = i.AreaId,
        AreaName = i.Area!.Name,
        Key = i.Project!.Key + "-" + i.Number.ToString(),
        ProjectName = i.Project!.Name,
        Title = i.Title,
        Description = i.Description,
        Type = i.Type,
        Status = i.Status,
        Priority = i.Priority,
        AssigneeId = i.AssigneeId,
        AssigneeName = i.AssigneeName,
        ReporterId = i.ReporterId,
        ReporterName = i.ReporterName,
        EstimateHours = i.EstimateHours,
        StoryPoints = i.StoryPoints,
        DueDate = i.DueDate,
        IsFlagged = i.IsFlagged,
        CreatedAt = i.CreatedAt,
        UpdatedAt = i.UpdatedAt
    };

    /// <summary>The list's fields by their DTO names (design section 5); the key sorts by number.</summary>
    private static readonly ListQueryOptions<Issue> ListOptions = new()
    {
        Fields = new ListFieldMap<Issue>()
            .Sort("key", i => i.Number)
            .SortAndFilter("title", i => i.Title)
            .SortAndFilter("type", i => i.Type)
            .SortAndFilter("status", i => i.Status)
            .SortAndFilter("priority", i => i.Priority)
            .Sort("assigneeName", i => i.AssigneeName)
            .Filter("assigneeId", i => i.AssigneeId)
            .Filter("isFlagged", i => i.IsFlagged)
            // GU-40: the Area column and filter
            .Filter("areaId", i => i.AreaId)
            .Sort("areaName", i => i.Area!.Name)
            .SortAndFilter("updatedAt", i => i.UpdatedAt)
            .SortAndFilter("createdAt", i => i.CreatedAt)
            .SortAndFilter("dueDate", i => i.DueDate)
            // The project's name, a nested field (GU-92D): one value on a project's list, the Project column across projects
            .SortAndFilter("projectName", i => i.Project!.Name)
            .Search(i => i.Title),
        DefaultOrder = q => q.OrderByDescending(i => i.CreatedAt),
        TieBreaker = i => i.Id
    };

    /// <summary>The list across projects (GU-92D): the same fields, newest update first (an issue never updated by its creation).</summary>
    private static readonly ListQueryOptions<Issue> AcrossOptions = new()
    {
        Fields = ListOptions.Fields,
        DefaultOrder = q => q.OrderByDescending(i => i.UpdatedAt ?? i.CreatedAt),
        TieBreaker = i => i.Id
    };

    private readonly ProjectTrackerDbContext _context;

    public IssueRepository(ProjectTrackerDbContext context, ITenantContext tenantContext, RecordSecurity security)
        : base(context, tenantContext, IssueMapper.ToDto, IssueMapper.ToEntity, security)
    {
        _context = context;
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<IssueDto>>> ListAsync(Guid projectId, FilterParams filter, CancellationToken cancellationToken = default)
    {
        // G7: the key is not stored, so a key-shaped search is a number; other text goes to the title search
        var number = IssueKeys.SearchedNumber(filter.SearchTerm);
        var filters = number is null ? filter : filter with { SearchTerm = null };
        return await GetAllInScopesAsync(
            filters,
            [projectId],
            q => number is null ? q.Where(i => i.ProjectId == projectId) : q.Where(i => i.ProjectId == projectId && i.Number == number),
            Row,
            ListOptions,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<Guid>>> ProjectsWithIssuesOfAsync(IReadOnlyCollection<Guid> people, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<IReadOnlyList<Guid>>();
        var tenantId = TenantContext.TenantId;
        var ids = people.ToList();
        // The (TenantId, AssigneeId) index (92A, for this list)
        var projects = await DbSet.AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.AssigneeId != null && ids.Contains(i.AssigneeId.Value))
            .Select(i => i.ProjectId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return OperationResult<IReadOnlyList<Guid>>.Ok(projects);
    }

    /// <summary>
    /// What a search across projects means (GU-92D, GU-169): a key names its project (<c>WEB-12</c> is WEB's issue 12, by the
    /// current key) and a number alone (<c>12</c>) is issue 12 of any project; other text (no number) searches the title.
    /// One reading for the list and for the projects that hold a match, so the two cannot disagree.
    /// </summary>
    private static (int? Number, string? ProjectKey) ReadAcrossSearch(string? term)
    {
        if (IssueKeys.TryParse(term?.Trim(), out var key, out var parsed))
            return (parsed, key);
        return (IssueKeys.SearchedNumber(term), null);
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<Guid>>> ProjectsMatchingAsync(string searchTerm, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<IReadOnlyList<Guid>>();
        var tenantId = TenantContext.TenantId;
        var (number, projectKey) = ReadAcrossSearch(searchTerm);
        var issues = DbSet.AsNoTracking().Where(i => i.TenantId == tenantId);
        // The text is read as the list reads it: a number (and the project's key), else a title search (case-insensitive)
        issues = number is null
            ? issues.Where(ExpressionHelper.BuildContainsPredicate<Issue>((Expression<Func<Issue, string?>>)(i => i.Title), searchTerm))
            : projectKey is null
                ? issues.Where(i => i.Number == number)
                : issues.Where(i => i.Number == number && i.Project!.Key == projectKey);
        var projects = await issues.Select(i => i.ProjectId).Distinct().ToListAsync(cancellationToken);
        return OperationResult<IReadOnlyList<Guid>>.Ok(projects);
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<IssueDto>>> ListAcrossAsync(
        IReadOnlyCollection<Guid> projects, FilterParams filter, CancellationToken cancellationToken = default)
    {
        var ids = projects.ToList();
        var (number, projectKey) = ReadAcrossSearch(filter.SearchTerm);
        var filters = number is null ? filter : filter with { SearchTerm = null };
        return await GetAllInScopesAsync(
            filters,
            ids,
            q => number is null
                ? q.Where(i => ids.Contains(i.ProjectId))
                : projectKey is null
                    ? q.Where(i => ids.Contains(i.ProjectId) && i.Number == number)
                    : q.Where(i => ids.Contains(i.ProjectId) && i.Number == number && i.Project!.Key == projectKey),
            Row,
            AcrossOptions,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<IssueDto>> FindByKeyAsync(string projectKey, int number, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<IssueDto>();
        var tenantId = TenantContext.TenantId;
        // The project's old keys are rows of the key history too, so OLD-12 finds the issue now shown as WEB-12
        var found = await DbSet.AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.Number == number
                && _context.ProjectKeyHistory.Any(k => k.TenantId == tenantId && k.Key == projectKey && k.ProjectId == i.ProjectId))
            .Select(i => new { i.Id, i.ProjectId })
            .FirstOrDefaultAsync(cancellationToken);
        return found is null ? OperationResult<IssueDto>.NotFound() : await ReadAsync(found.Id, found.ProjectId, cancellationToken);
    }

    /// <inheritdoc />
    public override async Task<OperationResult<IssueDto>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<IssueDto>();
        var tenantId = TenantContext.TenantId;
        var projectId = await DbSet.AsNoTracking().Where(i => i.TenantId == tenantId && i.Id == id).Select(i => (Guid?)i.ProjectId).FirstOrDefaultAsync(cancellationToken);
        return projectId is null ? OperationResult<IssueDto>.NotFound() : await ReadAsync(id, projectId.Value, cancellationToken);
    }

    /// <inheritdoc />
    public Task<OperationResult<IReadOnlyList<Guid>>> AreasAllowedAsync(
        string permissionKey, Guid projectId, IReadOnlyCollection<Guid> areaIds, CancellationToken cancellationToken = default)
        => AccessKeysAllowedAsync(permissionKey, projectId, areaIds, cancellationToken);

    /// <inheritdoc />
    public Task<OperationResult<IReadOnlyList<Guid>>> PeopleWhoMayReadAsync(
        Guid projectId, Guid? areaId, IReadOnlyCollection<Guid> people, CancellationToken cancellationToken = default)
        => PeopleAllowedAsync(Secured.Permissions.Read, projectId, areaId, people, cancellationToken);

    /// <summary>The issue with its key, or not found when the person may not read it (its area's grants).</summary>
    private async Task<OperationResult<IssueDto>> ReadAsync(Guid id, Guid projectId, CancellationToken cancellationToken)
    {
        var readable = await AccessFilterAsync(Secured.Permissions.Read, [projectId], singleRecords: true, cancellationToken);
        var row = await DbSet.AsNoTracking().Where(i => i.Id == id).Where(readable).Select(Row).FirstOrDefaultAsync(cancellationToken);
        return row is null ? OperationResult<IssueDto>.NotFound() : OperationResult<IssueDto>.Ok(row);
    }

    /// <summary>
    /// Creates the issue in <see cref="IssueDto.ProjectId"/> with the project's next number (D1, R1.1, R1.2). In one
    /// transaction the project's counter goes up by one, which locks its row until the commit so that concurrent
    /// creates in the project wait their turn; then the issue is inserted with the new value. Run in the execution
    /// strategy (G2), so it stays correct if the context ever retries connections. The unique (project, number)
    /// index is the safety net. 404 when the project is not in the current organization.
    /// </summary>
    public override async Task<OperationResult<IssueDto>> AddAsync(IssueDto dto, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<IssueDto>();
        var tenantId = TenantContext.TenantId;
        var projectId = dto.ProjectId;
        // GU-40: an issue put in an area needs the create permission there (and read), and the area must be the project's
        if (dto.AreaId is Guid areaId)
        {
            var allowed = await CheckContainerAsync(projectId, areaId, Secured.Permissions.Create, cancellationToken);
            if (!allowed.Success)
                return allowed.AsFailure<IssueDto>();
        }

        // GU-125: inside the service's unit of work (the issue and its event together), take part in its transaction;
        // the counter's lock then lasts until that commit
        var created = _context.Database.CurrentTransaction is not null
            ? await InsertNumberedAsync()
            : await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
                var inserted = await InsertNumberedAsync();
                if (inserted.Success)
                    await transaction.CommitAsync(cancellationToken);
                return inserted;
            });

        if (!created.Success)
            return created.AsFailure<IssueDto>();
        var read = await GetByIdAsync(created.Data, cancellationToken);
        return read.Success ? OperationResult<IssueDto>.Ok(read.Data, "Created", 201) : read;

        async Task<OperationResult<Guid>> InsertNumberedAsync()
        {
            var counted = await _context.Projects
                .Where(p => p.Id == projectId && p.TenantId == tenantId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.LastIssueNumber, p => p.LastIssueNumber + 1), cancellationToken);
            if (counted == 0)
                return OperationResult<Guid>.NotFound();
            var number = await _context.Projects.AsNoTracking()
                .Where(p => p.Id == projectId)
                .Select(p => p.LastIssueNumber)
                .SingleAsync(cancellationToken);

            var entity = MapToEntity(dto);
            entity.TenantId = tenantId;
            entity.Number = number;
            DbSet.Add(entity);
            try
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                DiscardRejectedChanges(entity);
                return OperationResult<Guid>.Fail("A conflict occurred while saving the issue.", 409, ErrorCodes.Conflict);
            }
            return OperationResult<Guid>.Ok(entity.Id);
        }
    }

    /// <summary>Saves the issue's fields and returns it with its key.</summary>
    public override async Task<OperationResult<IssueDto>> UpdateAsync(Guid id, IssueDto dto, CancellationToken cancellationToken = default)
    {
        var saved = await base.UpdateAsync(id, dto, cancellationToken);
        return saved.Success ? await GetByIdAsync(id, cancellationToken) : saved;
    }
}
