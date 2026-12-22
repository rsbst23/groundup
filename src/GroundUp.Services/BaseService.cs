using FluentValidation;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using GroundUp.Services.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Services;

/// <summary>
/// Abstract base service providing shared infrastructure for all GroundUp
/// services: FluentValidation pipeline, event publishing, and error handling.
/// <para>
/// Derived services inject their own repository (via constructor) and define
/// methods with explicit input/output DTO types. No generic CRUD methods are
/// defined here — services own their business operations.
/// </para>
/// <para>
/// Validators are resolved from the DI container at call time, supporting
/// multiple DTO types per service (e.g., CreateOrderDto and UpdateOrderDto
/// in the same OrderService).
/// </para>
/// </summary>
public abstract class BaseService
{
    /// <summary>
    /// The event bus for publishing entity lifecycle events.
    /// </summary>
    protected IEventBus EventBus { get; }

    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="BaseService"/>.
    /// </summary>
    /// <param name="eventBus">The event bus for publishing lifecycle events.</param>
    /// <param name="serviceProvider">
    /// The DI service provider for resolving FluentValidation validators at runtime.
    /// </param>
    protected BaseService(IEventBus eventBus, IServiceProvider serviceProvider)
    {
        EventBus = eventBus;
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Validates a DTO using the FluentValidation validator registered in DI.
    /// Returns null if validation passes or no validator is registered for the type.
    /// Returns a 400 OperationResult with the messages and the field errors (GU-92) if validation fails.
    /// </summary>
    /// <typeparam name="TDto">The DTO type to validate.</typeparam>
    /// <param name="dto">The DTO instance to validate.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Null on success; BadRequest OperationResult on failure.</returns>
    protected async Task<OperationResult<TDto>?> ValidateAsync<TDto>(
        TDto dto,
        CancellationToken cancellationToken = default)
    {
        var validator = _serviceProvider.GetService<IValidator<TDto>>();
        if (validator is null)
            return null;

        var validationResult = await validator.ValidateAsync(dto, cancellationToken);
        if (validationResult.IsValid)
            return null;

        return validationResult.ToFailure<TDto>();
    }

    /// <summary>
    /// Publishes an event via the event bus, catching and swallowing any exceptions.
    /// Event publishing is fire-and-forget — failures never affect the operation result.
    /// </summary>
    protected async Task PublishEventSafelyAsync<TEvent>(
        TEvent @event,
        CancellationToken cancellationToken = default)
        where TEvent : IEvent
    {
        try
        {
            await EventBus.PublishAsync(@event, cancellationToken);
        }
        catch (Exception)
        {
            // Fire-and-forget: event publishing failures do not affect the operation result
        }
    }

    /// <summary>
    /// Saves a change and publishes its event in one database transaction (GU-125): runs <paramref name="save"/> in
    /// <paramref name="unitOfWork"/>'s transaction and, when it succeeds, publishes the event <paramref name="eventFor"/>
    /// makes from its result (none when it returns null). With the outbox the event is stored in the same transaction, so
    /// either both are saved or neither: a failed result rolls the change back, and an event that cannot be stored fails
    /// the operation (the exception propagates, 500). Its immediate listeners run after the commit. Use the unit of work
    /// of the context the repository saves in.
    /// </summary>
    /// <typeparam name="T">The result's data type.</typeparam>
    /// <typeparam name="TEvent">The event's type.</typeparam>
    /// <param name="unitOfWork">The unit of work of the repository's database context.</param>
    /// <param name="save">The repository call.</param>
    /// <param name="eventFor">The event for the saved result, or null for none.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The repository's result.</returns>
    protected Task<OperationResult<T>> SaveAndPublishAsync<T, TEvent>(
        IUnitOfWork unitOfWork,
        Func<CancellationToken, Task<OperationResult<T>>> save,
        Func<T, TEvent?> eventFor,
        CancellationToken cancellationToken = default)
        where TEvent : class, IEvent
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(save);
        ArgumentNullException.ThrowIfNull(eventFor);
        return unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var result = await save(ct);
            if (result.Success && result.Data is not null && eventFor(result.Data) is { } @event)
                await EventBus.PublishAsync(@event, ct);
            return result;
        }, cancellationToken);
    }

    /// <summary>
    /// <see cref="SaveAndPublishAsync{T, TEvent}"/> for a change with no data in its result (a delete): publishes
    /// <paramref name="eventFor"/>'s event when <paramref name="save"/> succeeds, in the same transaction.
    /// </summary>
    protected async Task<OperationResult> SaveAndPublishAsync<TEvent>(
        IUnitOfWork unitOfWork,
        Func<CancellationToken, Task<OperationResult>> save,
        Func<TEvent?> eventFor,
        CancellationToken cancellationToken = default)
        where TEvent : class, IEvent
    {
        ArgumentNullException.ThrowIfNull(save);
        ArgumentNullException.ThrowIfNull(eventFor);
        var result = await SaveAndPublishAsync(unitOfWork, async ct =>
        {
            var saved = await save(ct);
            return saved.Success ? OperationResult<bool>.Ok(true, saved.Message, saved.StatusCode) : saved.AsFailure<bool>();
        }, _ => eventFor(), cancellationToken);
        return result.Success ? OperationResult.Ok(result.Message, result.StatusCode) : result.AsFailure();
    }}
