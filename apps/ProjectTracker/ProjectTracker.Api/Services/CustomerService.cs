using GroundUp.Core;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Repositories;
using GroundUp.Services;

namespace ProjectTracker.Api.Services;

public class CustomerService : BaseService
{
    private readonly IBaseRepository<CustomerDto> _repository;
    private readonly OrderRepository _orders;

    public CustomerService(
        IBaseRepository<CustomerDto> repository,
        OrderRepository orders,
        IEventBus eventBus,
        IServiceProvider serviceProvider)
        : base(eventBus, serviceProvider)
    {
        _repository = repository;
        _orders = orders;
    }

    public Task<OperationResult<PaginatedData<CustomerDto>>> GetAllAsync(
        FilterParams filterParams, CancellationToken ct = default)
        => _repository.GetAllAsync(filterParams, ct);

    public Task<OperationResult<CustomerDto>> GetByIdAsync(
        Guid id, CancellationToken ct = default)
        => _repository.GetByIdAsync(id, ct);

    public async Task<OperationResult<CustomerDto>> AddAsync(
        CustomerDto dto, CancellationToken ct = default)
    {
        var error = await ValidateAsync(dto, ct);
        if (error is not null) return error;

        var result = await _repository.AddAsync(dto, ct);
        if (result.Success)
            await PublishEventSafelyAsync(new EntityCreatedEvent<CustomerDto> { Entity = result.Data! }, ct);
        return result;
    }

    public async Task<OperationResult<CustomerDto>> UpdateAsync(
        Guid id, CustomerDto dto, CancellationToken ct = default)
    {
        var error = await ValidateAsync(dto, ct);
        if (error is not null) return error;

        var result = await _repository.UpdateAsync(id, dto, ct);
        if (result.Success)
            await PublishEventSafelyAsync(new EntityUpdatedEvent<CustomerDto> { Entity = result.Data! }, ct);
        return result;
    }

    public async Task<OperationResult> DeleteAsync(
        Guid id, CancellationToken ct = default)
    {
        // The orders' foreign key restricts the delete: say so instead of failing in the database
        if (await _orders.CustomerHasOrdersAsync(id, ct))
            return OperationResult.Fail("The customer has orders; delete them first.", 409, ErrorCodes.Conflict);

        var result = await _repository.DeleteAsync(id, ct);
        if (result.Success)
            await PublishEventSafelyAsync(new EntityDeletedEvent<CustomerDto> { EntityId = id }, ct);
        return result;
    }
}
