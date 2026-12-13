using GroundUp.Core.Abstractions;
using GroundUp.Repositories;
using GroundUp.Sample.Data;
using GroundUp.Sample.Dtos;
using GroundUp.Sample.Entities;
using GroundUp.Sample.Mappers;

namespace GroundUp.Sample.Repositories;

public class WorkspaceRepository : BaseTenantRepository<Workspace, WorkspaceDto>
{
    public WorkspaceRepository(SampleDbContext context, ITenantContext tenantContext)
        : base(context, tenantContext, WorkspaceMapper.ToDto, WorkspaceMapper.ToEntity)
    {
    }
}
