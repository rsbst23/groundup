using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using GroundUp.Services;

namespace GroundUp.Tests.Host.TestItems;

/// <summary>Pass-through CRUD with validation and events, as an application's simple service.</summary>
public class TestItemService : BaseService
{
    private readonly IBaseRepository<TestItemDto> _repository;

    public TestItemService(IBaseRepository<TestItemDto> repository, IEventBus eventBus, IServiceProvider serviceProvider)
        : base(eventBus, serviceProvider)
    {
        _repository = repository;
    }

    public Task<OperationResult<PaginatedData<TestItemDto>>> GetAllAsync(FilterParams filterParams, CancellationToken ct = default)
        => _repository.GetAllAsync(filterParams, ct);

    public Task<OperationResult<TestItemDto>> GetByIdAsync(Guid id, CancellationToken ct = default)
        => _repository.GetByIdAsync(id, ct);

    public async Task<OperationResult<TestItemDto>> AddAsync(TestItemDto dto, CancellationToken ct = default)
    {
        var error = await ValidateAsync(dto, ct);
        if (error is not null) return error;
        var result = await _repository.AddAsync(dto, ct);
        if (result.Success)
            await PublishEventSafelyAsync(new EntityCreatedEvent<TestItemDto> { Entity = result.Data! }, ct);
        return result;
    }

    public async Task<OperationResult<TestItemDto>> UpdateAsync(Guid id, TestItemDto dto, CancellationToken ct = default)
    {
        var error = await ValidateAsync(dto, ct);
        if (error is not null) return error;
        var result = await _repository.UpdateAsync(id, dto, ct);
        if (result.Success)
            await PublishEventSafelyAsync(new EntityUpdatedEvent<TestItemDto> { Entity = result.Data! }, ct);
        return result;
    }

    public async Task<OperationResult> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var result = await _repository.DeleteAsync(id, ct);
        if (result.Success)
            await PublishEventSafelyAsync(new EntityDeletedEvent<TestItemDto> { EntityId = id }, ct);
        return result;
    }
}