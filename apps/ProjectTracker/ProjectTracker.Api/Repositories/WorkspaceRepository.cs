using GroundUp.Core.Abstractions;
using GroundUp.Repositories;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Mappers;

namespace ProjectTracker.Api.Repositories;

public class WorkspaceRepository : BaseTenantRepository<Workspace, WorkspaceDto>
{
    public WorkspaceRepository(ProjectTrackerDbContext context, ITenantContext tenantContext)
        : base(context, tenantContext, WorkspaceMapper.ToDto, WorkspaceMapper.ToEntity)
    {
    }
}
