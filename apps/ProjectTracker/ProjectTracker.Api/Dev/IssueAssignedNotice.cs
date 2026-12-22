using GroundUp.Events;
using ProjectTracker.Api.Dtos;

namespace ProjectTracker.Api.Dev;

/// <summary>
/// Development only (GU-125): something that responds to events, for the demo. When an issue is created with an
/// assignee, or its assignee changes to someone, it puts "WEB-12 was assigned to you" in the <see cref="DevMailbox"/>
/// for that person. A durable listener, so it runs from the outbox after the change is saved, is retried when it fails,
/// and is idempotent by event id (a redelivered event adds no second notice). Notifications (GU-44) replace it.
/// </summary>
public sealed class IssueAssignedNotice :
    IDurableEventHandler<EntityCreatedEvent<IssueDto>>,
    IDurableEventHandler<EntityUpdatedEvent<IssueDto>>
{
    private readonly DevMailbox _mailbox;
    private readonly TimeProvider _time;
    private readonly ILogger<IssueAssignedNotice> _logger;

    /// <summary>Creates the listener.</summary>
    public IssueAssignedNotice(DevMailbox mailbox, TimeProvider time, ILogger<IssueAssignedNotice> logger)
    {
        _mailbox = mailbox;
        _time = time;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task HandleAsync(EntityCreatedEvent<IssueDto> @event, CancellationToken cancellationToken = default)
    {
        Notify(@event.EventId, @event.Entity);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task HandleAsync(EntityUpdatedEvent<IssueDto> @event, CancellationToken cancellationToken = default)
    {
        // Only when the assignee changed: other changes of an assigned issue send nothing
        if (@event.Changes.Any(c => c.Field == "assigneeId"))
            Notify(@event.EventId, @event.Entity);
        return Task.CompletedTask;
    }

    private void Notify(Guid eventId, IssueDto issue)
    {
        if (issue.AssigneeId is not { } assignee || string.IsNullOrEmpty(issue.Key))
            return;
        var to = issue.AssigneeName ?? "the assignee";
        var added = _mailbox.AddNotice(new DevNotice(
            eventId, assignee, to, $"{issue.Key} was assigned to you: {issue.Title}", issue.Key, _time.GetUtcNow().UtcDateTime));
        if (added)
            _logger.LogInformation("Dev mailbox: {IssueKey} assigned to user {UserId} (EventId: {EventId})", issue.Key, assignee, eventId);
    }
}