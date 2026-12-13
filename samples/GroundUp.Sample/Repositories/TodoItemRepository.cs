using GroundUp.Core.Abstractions;
using GroundUp.Repositories;
using GroundUp.Sample.Data;
using GroundUp.Sample.Dtos;
using GroundUp.Sample.Entities;
using GroundUp.Sample.Mappers;

namespace GroundUp.Sample.Repositories;

/// <summary>
/// Todo items of the request's organization (GU-92). Soft-deletable: a delete keeps the row, hidden
/// from every read.
/// </summary>
public class TodoItemRepository : BaseTenantRepository<TodoItem, TodoItemDto>
{
    public TodoItemRepository(SampleDbContext context, ITenantContext tenantContext)
        : base(context, tenantContext, TodoItemMapper.ToDto, TodoItemMapper.ToEntity)
    {
    }
}