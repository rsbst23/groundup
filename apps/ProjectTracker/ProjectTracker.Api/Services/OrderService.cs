using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Repositories;
using GroundUp.Services;

namespace ProjectTracker.Api.Services;

public class OrderService : BaseService, IOrderService
{
    private readonly OrderRepository _repository;
    private readonly IBaseRepository<CustomerDto> _customers;

    public OrderService(
        OrderRepository repository,
        IBaseRepository<CustomerDto> customers,
        IEventBus eventBus,
        IServiceProvider serviceProvider)
        : base(eventBus, serviceProvider)
    {
        _repository = repository;
        _customers = customers;
    }

    public async Task<OperationResult<PaginatedData<OrderListDto>>> GetAllAsync(
        FilterParams filterParams, CancellationToken ct = default)
        => await _repository.GetAllAsync(filterParams, ct);

    public async Task<OperationResult<OrderDetailDto>> GetByIdAsync(
        Guid id, CancellationToken ct = default)
        => await _repository.GetDetailByIdAsync(id, ct);

    public async Task<OperationResult<OrderDetailDto>> CreateAsync(
        CreateOrderDto dto, CancellationToken ct = default)
    {
        var error = await ValidateAsync(dto, ct);
        if (error is not null)
            return error.AsFailure<OrderDetailDto>();

        // The customer must be in the organization (the customer repository only sees its customers)
        var customer = await _customers.GetByIdAsync(dto.CustomerId, ct);
        if (customer.StatusCode == 404)
            return OperationResult<OrderDetailDto>.FieldFailure(
                "customerId", "The customer is not in this organization.", "CustomerNotFound");
        if (!customer.Success)
            return customer.AsFailure<OrderDetailDto>();

        var result = await _repository.CreateOrderAsync(dto, ct);
        if (result.Success)
            await PublishEventSafelyAsync(
                new EntityCreatedEvent<OrderDetailDto> { Entity = result.Data! }, ct);
        return result;
    }

    public async Task<OperationResult<OrderDetailDto>> UpdateAsync(
        Guid id, UpdateOrderDto dto, CancellationToken ct = default)
    {
        var error = await ValidateAsync(dto, ct);
        if (error is not null)
            return error.AsFailure<OrderDetailDto>();

        var result = await _repository.UpdateOrderAsync(id, dto, ct);
        if (result.Success)
            await PublishEventSafelyAsync(
                new EntityUpdatedEvent<OrderDetailDto> { Entity = result.Data! }, ct);
        return result;
    }

    public async Task<OperationResult> DeleteAsync(
        Guid id, CancellationToken ct = default)
    {
        var result = await _repository.DeleteAsync(id, ct);
        if (result.Success)
            await PublishEventSafelyAsync(
                new EntityDeletedEvent<OrderDetailDto> { EntityId = id }, ct);
        return result;
    }
}
