using GroundUp.Core.Abstractions;
using GroundUp.Repositories;
using GroundUp.Sample.Data;
using GroundUp.Sample.Dtos;
using GroundUp.Sample.Entities;
using GroundUp.Sample.Mappers;

namespace GroundUp.Sample.Repositories;

/// <summary>
/// Customers of the request's organization (GU-92): every read, update and delete is limited to it,
/// and a new customer belongs to it.
/// </summary>
public class CustomerRepository : BaseTenantRepository<Customer, CustomerDto>
{
    public CustomerRepository(SampleDbContext context, ITenantContext tenantContext)
        : base(context, tenantContext, CustomerMapper.ToDto, CustomerMapper.ToEntity) { }
}