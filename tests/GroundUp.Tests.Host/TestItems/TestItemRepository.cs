using GroundUp.Core.Abstractions;
using GroundUp.Repositories;
using GroundUp.Tests.Host.Data;

namespace GroundUp.Tests.Host.TestItems;

/// <summary>Test items of the request's organization.</summary>
public class TestItemRepository : BaseTenantRepository<TestItem, TestItemDto>
{
    public TestItemRepository(HostDbContext context, ITenantContext tenantContext)
        : base(context, tenantContext, TestItemMapper.ToDto, TestItemMapper.ToEntity) { }
}