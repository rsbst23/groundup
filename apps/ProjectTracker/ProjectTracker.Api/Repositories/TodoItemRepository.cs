using GroundUp.Core.Abstractions;
using GroundUp.Repositories;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Mappers;

namespace ProjectTracker.Api.Repositories;

/// <summary>
/// Todo items of the request's organization (GU-92). Soft-deletable: a delete keeps the row, hidden
/// from every read.
/// </summary>
public class TodoItemRepository : BaseTenantRepository<TodoItem, TodoItemDto>
{
    public TodoItemRepository(ProjectTrackerDbContext context, ITenantContext tenantContext)
        : base(context, tenantContext, TodoItemMapper.ToDto, TodoItemMapper.ToEntity)
    {
    }
}