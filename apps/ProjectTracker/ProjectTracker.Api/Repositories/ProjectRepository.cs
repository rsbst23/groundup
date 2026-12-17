using GroundUp.Core.Abstractions;
using GroundUp.Repositories;
using Microsoft.EntityFrameworkCore;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Mappers;

namespace ProjectTracker.Api.Repositories;

public class ProjectRepository : BaseTenantRepository<Project, ProjectDto>, IProjectRepository
{
    private readonly ProjectTrackerDbContext _context;

    public ProjectRepository(ProjectTrackerDbContext context, ITenantContext tenantContext)
        : base(context, tenantContext, ProjectMapper.ToDto, ProjectMapper.ToEntity)
    {
        _context = context;
    }

    /// <inheritdoc />
    public async Task<bool> KeyTakenAsync(string key, Guid? exceptProjectId, CancellationToken cancellationToken = default)
    {
        var tenantId = TenantContext.TenantId;
        return await _context.ProjectKeyHistory.AsNoTracking()
            .AnyAsync(k => k.TenantId == tenantId && k.Key == key && k.ProjectId != exceptProjectId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> KeysStartingWithAsync(string prefix, CancellationToken cancellationToken = default)
    {
        var tenantId = TenantContext.TenantId;
        return await _context.ProjectKeyHistory.AsNoTracking()
            .Where(k => k.TenantId == tenantId && k.Key.StartsWith(prefix))
            .Select(k => k.Key)
            .ToListAsync(cancellationToken);
    }
}
