using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Repositories;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Mappers;
using Microsoft.EntityFrameworkCore;

namespace ProjectTracker.Api.Repositories;

/// <summary>
/// Orders of the request's organization (GU-92). Uses OrderListDto as the base TDto (for GetAll and
/// Delete, filtered by the base class), with its own methods for the detail, create and update DTOs,
/// which filter by the organization and set it themselves.
/// </summary>
public class OrderRepository : BaseTenantRepository<Order, OrderListDto>
{
    public OrderRepository(ProjectTrackerDbContext context, ITenantContext tenantContext)
        : base(context, tenantContext, OrderMapper.ToListDto, _ => throw new NotSupportedException("Use CreateOrder instead"))
    {
    }

    /// <summary>
    /// Override GetAllAsync to include Customer for the CustomerName field in OrderListDto.
    /// </summary>
    public override Task<OperationResult<PaginatedData<OrderListDto>>> GetAllAsync(
        FilterParams filterParams, CancellationToken cancellationToken = default)
    {
        return base.GetAllAsync(filterParams, q => q.Include(o => o.Customer), cancellationToken);
    }

    /// <summary>
    /// Custom method: Get order detail with full customer info.
    /// </summary>
    public async Task<OperationResult<OrderDetailDto>> GetDetailByIdAsync(
        Guid id, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<OrderDetailDto>();

        var entity = await InTenant().AsNoTracking()
            .Include(o => o.Customer)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

        if (entity is null)
            return OperationResult<OrderDetailDto>.NotFound();

        return OperationResult<OrderDetailDto>.Ok(OrderMapper.ToDetailDto(entity));
    }

    /// <summary>
    /// Custom method: Create order from CreateOrderDto, in the request's organization. The caller
    /// checks that the customer is in it (OrderService).
    /// </summary>
    public async Task<OperationResult<OrderDetailDto>> CreateOrderAsync(
        CreateOrderDto dto, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<OrderDetailDto>();

        try
        {
            var entity = OrderMapper.FromCreateDto(dto);
            entity.TenantId = TenantContext.TenantId;
            DbSet.Add(entity);
            await Context.SaveChangesAsync(cancellationToken);

            // Reload with Customer included for the response
            var created = await DbSet.AsNoTracking()
                .Include(o => o.Customer)
                .FirstAsync(o => o.Id == entity.Id, cancellationToken);

            return OperationResult<OrderDetailDto>.Ok(OrderMapper.ToDetailDto(created), "Created", 201);
        }
        catch (DbUpdateException)
        {
            return OperationResult<OrderDetailDto>.Fail(
                "A conflict occurred while saving the order.", 409, GroundUp.Core.ErrorCodes.Conflict);
        }
    }

    /// <summary>
    /// Custom method: Update order from UpdateOrderDto; an order of another organization is not found.
    /// </summary>
    public async Task<OperationResult<OrderDetailDto>> UpdateOrderAsync(
        Guid id, UpdateOrderDto dto, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<OrderDetailDto>();

        try
        {
            var entity = await InTenant().FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
            if (entity is null)
                return OperationResult<OrderDetailDto>.NotFound();

            entity.Status = dto.Status;
            entity.Total = dto.Total;
            entity.ItemCount = dto.ItemCount;
            entity.IsUrgent = dto.IsUrgent;
            entity.Priority = Enum.TryParse<OrderPriority>(dto.Priority, true, out var p) ? p : entity.Priority;
            entity.ShippingWeight = dto.ShippingWeight;
            entity.TrackingNumber = dto.TrackingNumber;
            entity.ShipDate = dto.ShipDate;
            entity.DiscountPercent = dto.DiscountPercent;
            await Context.SaveChangesAsync(cancellationToken);

            // Reload with Customer included for the response
            var updated = await DbSet.AsNoTracking()
                .Include(o => o.Customer)
                .FirstAsync(o => o.Id == entity.Id, cancellationToken);

            return OperationResult<OrderDetailDto>.Ok(OrderMapper.ToDetailDto(updated));
        }
        catch (DbUpdateException)
        {
            return OperationResult<OrderDetailDto>.Fail(
                "A conflict occurred while updating the order.", 409, GroundUp.Core.ErrorCodes.Conflict);
        }
    }

    /// <summary>
    /// Whether the customer has orders in the request's organization (a customer with orders cannot be
    /// deleted: the foreign key restricts it). False without an organization.
    /// </summary>
    public Task<bool> CustomerHasOrdersAsync(Guid customerId, CancellationToken cancellationToken = default)
        => HasTenant
            ? InTenant().AnyAsync(o => o.CustomerId == customerId, cancellationToken)
            : Task.FromResult(false);

    private IQueryable<Order> InTenant() => DbSet.Where(o => o.TenantId == TenantContext.TenantId);
}