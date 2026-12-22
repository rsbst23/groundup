using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Events.Outbox;
using GroundUp.Services.Events;
using Microsoft.AspNetCore.Mvc;

namespace GroundUp.Api.Controllers.Events;

/// <summary>
/// The stored events over HTTP (GU-125): the list, one event with its deliveries, and retrying or dismissing a failed
/// delivery. A thin adapter: who sees what is decided by <see cref="IEventsService"/>.
/// </summary>
[Route("api/events")]
public sealed class EventsController : BaseController
{
    private readonly IEventsService _events;

    /// <summary>Creates the controller.</summary>
    public EventsController(IEventsService events)
    {
        _events = events;
    }

    /// <summary>A page of events, newest first, with the pagination headers.</summary>
    [HttpGet]
    public async Task<ActionResult<OperationResult<PaginatedData<OutboxEventDto>>>> List(
        [FromQuery] FilterParams filterParams, CancellationToken cancellationToken = default)
    {
        var result = await _events.ListAsync(filterParams, cancellationToken);
        if (result.Success && result.Data is not null)
            AddPaginationHeaders(result.Data);
        return ToActionResult(result);
    }

    /// <summary>One event with its content and each listener's delivery.</summary>
    [HttpGet("{eventId:guid}")]
    public async Task<ActionResult<OperationResult<OutboxEventDetailDto>>> Get(Guid eventId, CancellationToken cancellationToken = default)
        => ToActionResult(await _events.GetAsync(eventId, cancellationToken));

    /// <summary>Retries a failed delivery now.</summary>
    [HttpPost("{eventId:guid}/deliveries/{deliveryId:guid}/retry")]
    public async Task<ActionResult<OperationResult<OutboxEventDetailDto>>> Retry(Guid eventId, Guid deliveryId, CancellationToken cancellationToken = default)
        => ToActionResult(await _events.RetryAsync(eventId, deliveryId, cancellationToken));

    /// <summary>Dismisses a failed delivery.</summary>
    [HttpPost("{eventId:guid}/deliveries/{deliveryId:guid}/dismiss")]
    public async Task<ActionResult<OperationResult<OutboxEventDetailDto>>> Dismiss(Guid eventId, Guid deliveryId, CancellationToken cancellationToken = default)
        => ToActionResult(await _events.DismissAsync(eventId, deliveryId, cancellationToken));
}