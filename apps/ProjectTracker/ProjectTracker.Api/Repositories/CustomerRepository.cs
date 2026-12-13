using GroundUp.Core.Abstractions;
using GroundUp.Repositories;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Mappers;

namespace ProjectTracker.Api.Repositories;

/// <summary>
/// Customers of the request's organization (GU-92): every read, update and delete is limited to it,
/// and a new customer belongs to it.
/// </summary>
public class CustomerRepository : BaseTenantRepository<Customer, CustomerDto>
{
    public CustomerRepository(ProjectTrackerDbContext context, ITenantContext tenantContext)
        : base(context, tenantContext, CustomerMapper.ToDto, CustomerMapper.ToEntity) { }
}