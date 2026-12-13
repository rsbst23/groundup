using GroundUp.Core.Abstractions;
using GroundUp.Repositories;

using GroundUp.Tests.Host.Data;

namespace GroundUp.Tests.Host.Teams;

public class TeamRepository : BaseTenantRepository<Team, TeamDto>
{
    public TeamRepository(HostDbContext context, ITenantContext tenantContext)
        : base(context, tenantContext, TeamMapper.ToDto, TeamMapper.ToEntity)
    {
    }
}
