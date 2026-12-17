using GroundUp.Core.Abstractions;
using GroundUp.Repositories;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Mappers;

namespace ProjectTracker.Api.Repositories;

public class ProjectRepository : BaseTenantRepository<Project, ProjectDto>
{
    public ProjectRepository(ProjectTrackerDbContext context, ITenantContext tenantContext)
        : base(context, tenantContext, ProjectMapper.ToDto, ProjectMapper.ToEntity)
    {
    }
}
