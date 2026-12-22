using GroundUp.Api.Controllers;
using GroundUp.Core.Diagnostics;
using GroundUp.Core.Results;
using GroundUp.Events;
using GroundUp.Events.Outbox;
using ProjectTracker.Api.Dev;
using Microsoft.AspNetCore.Mvc;

namespace ProjectTracker.Api.Controllers;

/// <summary>
/// Development tools of the sample app (GU-90). Not part of the framework. Every action is 404 unless
/// the app runs in Development (the tools are only registered there).
/// </summary>
[Route("api/dev")]
public sealed class DevController : BaseController
{
    private readonly DevMailbox? _mailbox;
    private readonly DevListenerFaults? _faults;
    private readonly IOutboxControl? _outbox;
    private readonly DurableListenerRegistry? _listeners;

    /// <summary>
    /// Initializes a new instance of <see cref="DevController"/>. The mailbox is null outside Development, and the
    /// outbox's control without the outbox.
    /// </summary>
    public DevController(IServiceProvider services)
    {
        _mailbox = services.GetService<DevMailbox>();
        _faults = services.GetService<DevListenerFaults>();
        _outbox = services.GetService<IOutboxControl>();
        _listeners = services.GetService<DurableListenerRegistry>();
    }

    /// <summary>The notices kept instead of being emailed (GU-125: "WEB-12 was assigned to you"), newest first. Needs a signed-in user.</summary>
    [HttpGet("notices")]
    public ActionResult<OperationResult<IReadOnlyList<DevNotice>>> Notices()
    {
        if (_mailbox is null)
            return NotFound();
        if (User.Identity?.IsAuthenticated != true)
            return Unauthorized();
        return ToActionResult(OperationResult<IReadOnlyList<DevNotice>>.Ok(_mailbox.Notices()));
    }

    /// <summary>Whether outbox delivery is paused, and the durable listeners with their planned failures (GU-125). Needs a signed-in user.</summary>
    [HttpGet("events")]
    public ActionResult<OperationResult<DevEventsDto>> Events()
        => Guarded() ?? ToActionResult(OperationResult<DevEventsDto>.Ok(EventsView()));

    /// <summary>Pauses the outbox worker: changes are saved and their events wait.</summary>
    [HttpPost("events/pause")]
    public ActionResult<OperationResult<DevEventsDto>> Pause() => SetPaused(true);

    /// <summary>Resumes the outbox worker: the waiting events are delivered.</summary>
    [HttpPost("events/resume")]
    public ActionResult<OperationResult<DevEventsDto>> Resume() => SetPaused(false);

    /// <summary>Makes a durable listener fail its next deliveries on purpose (0 clears); 400 for an unknown listener or a count outside 0 to 10.</summary>
    [HttpPost("events/faults")]
    public ActionResult<OperationResult<DevEventsDto>> Faults([FromBody] DevListenerFaultDto request)
    {
        if (Guarded() is { } refused)
            return refused;
        if (request.Count is < 0 or > DevListenerFaults.MaxCount)
            return ToActionResult(OperationResult<DevEventsDto>.FieldFailure("count", $"Between 0 and {DevListenerFaults.MaxCount}."));
        if (_listeners!.AllListeners.All(type => EventTypeNames.Of(type) != request.Listener))
            return ToActionResult(OperationResult<DevEventsDto>.FieldFailure("listener", "No durable listener has this name."));
        _faults!.Set(request.Listener, request.Count);
        return ToActionResult(OperationResult<DevEventsDto>.Ok(EventsView()));
    }

    private ActionResult<OperationResult<DevEventsDto>> SetPaused(bool paused)
    {
        if (Guarded() is { } refused)
            return refused;
        _outbox!.Paused = paused;
        // Resuming: deliver what waited now, not at the next poll
        if (!paused)
            HttpContext.RequestServices.GetService<OutboxSignal>()?.Notify();
        return ToActionResult(OperationResult<DevEventsDto>.Ok(EventsView()));
    }

    /// <summary>404 outside Development or without the outbox; 401 when not signed in; else null.</summary>
    private ActionResult? Guarded()
    {
        if (_mailbox is null || _faults is null || _outbox is null || _listeners is null)
            return NotFound();
        if (User.Identity?.IsAuthenticated != true)
            return Unauthorized();
        return null;
    }

    private DevEventsDto EventsView() => new(
        _outbox!.Paused,
        _listeners!.AllListeners
            .Select(type => (Name: EventTypeNames.Of(type), Type: type))
            .Select(l => new DevListenerDto(l.Name, GroundUpTelemetry.DisplayName(l.Type), _faults!.RemainingFor(l.Name)))
            .ToList());

    /// <summary>
    /// The invitation emails kept instead of being sent, newest first (the last 50). Needs a signed-in
    /// user. The links contain invitation tokens, which work like passwords: a development tool only.
    /// </summary>
    [HttpGet("invitation-emails")]
    public ActionResult<OperationResult<IReadOnlyList<DevEmail>>> InvitationEmails()
    {
        if (_mailbox is null)
        {
            return NotFound();
        }

        if (User.Identity?.IsAuthenticated != true)
        {
            return Unauthorized();
        }

        return ToActionResult(OperationResult<IReadOnlyList<DevEmail>>.Ok(_mailbox.List()));
    }
}
