using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Repositories;
using Microsoft.EntityFrameworkCore;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Mappers;

namespace ProjectTracker.Api.Repositories;

/// <inheritdoc cref="IProjectStarRepository" />
public sealed class ProjectStarRepository : BaseTenantRepository<ProjectStar, StarredProjectDto>, IProjectStarRepository
{
    private readonly ProjectTrackerDbContext _context;

    public ProjectStarRepository(ProjectTrackerDbContext context, ITenantContext tenantContext)
        : base(context, tenantContext, ProjectStarMapper.ToDto, ProjectStarMapper.ToEntity)
    {
        _context = context;
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<StarredProjectDto>>> ListAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<IReadOnlyList<StarredProjectDto>>();
        var tenantId = TenantContext.TenantId;
        // The project's key and name as they are now; two stars of the same moment keep the order of their names
        var rows = await (
                from star in DbSet.AsNoTracking()
                join project in _context.Projects.AsNoTracking() on star.ProjectId equals project.Id
                where star.TenantId == tenantId && star.UserId == userId && project.TenantId == tenantId
                orderby star.StarredAt, project.Name
                select new StarredProjectDto { ProjectId = project.Id, Key = project.Key, Name = project.Name, StarredAt = star.StarredAt })
            .ToListAsync(cancellationToken);
        return OperationResult<IReadOnlyList<StarredProjectDto>>.Ok(rows);
    }

    /// <inheritdoc />
    public async Task<OperationResult<StarredProjectDto?>> FindAsync(Guid userId, Guid projectId, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<StarredProjectDto?>();
        var tenantId = TenantContext.TenantId;
        var star = await DbSet.AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.UserId == userId && s.ProjectId == projectId, cancellationToken);
        return OperationResult<StarredProjectDto?>.Ok(star is null ? null : ProjectStarMapper.ToDto(star));
    }

    /// <inheritdoc />
    public async Task<OperationResult<int>> CountAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<int>();
        var tenantId = TenantContext.TenantId;
        var count = await DbSet.CountAsync(s => s.TenantId == tenantId && s.UserId == userId, cancellationToken);
        return OperationResult<int>.Ok(count);
    }

    /// <inheritdoc />
    public async Task<OperationResult<StarredProjectDto>> AddAsync(Guid userId, Guid projectId, DateTime starredAt, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<StarredProjectDto>();
        var existing = await FindAsync(userId, projectId, cancellationToken);
        if (!existing.Success)
            return existing.AsFailure<StarredProjectDto>();
        if (existing.Data is not null)
            return OperationResult<StarredProjectDto>.Ok(existing.Data);

        var star = new ProjectStar { TenantId = TenantContext.TenantId, UserId = userId, ProjectId = projectId, StarredAt = starredAt };
        try
        {
            DbSet.Add(star);
            await Context.SaveChangesAsync(cancellationToken);
            return OperationResult<StarredProjectDto>.Ok(ProjectStarMapper.ToDto(star));
        }
        catch (DbUpdateException)
        {
            // Another request starred it in the same moment (the unique index): that star stands
            DiscardRejectedChanges(star);
            var raced = await FindAsync(userId, projectId, cancellationToken);
            return raced.Success && raced.Data is not null
                ? OperationResult<StarredProjectDto>.Ok(raced.Data)
                : OperationResult<StarredProjectDto>.Fail("The star could not be saved.", 409, ErrorCodes.Conflict);
        }
    }

    /// <inheritdoc />
    public async Task<OperationResult> RemoveAsync(Guid userId, Guid projectId, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<bool>().AsFailure();
        var tenantId = TenantContext.TenantId;
        await DbSet
            .Where(s => s.TenantId == tenantId && s.UserId == userId && s.ProjectId == projectId)
            .ExecuteDeleteAsync(cancellationToken);
        return OperationResult.Ok();
    }
}
