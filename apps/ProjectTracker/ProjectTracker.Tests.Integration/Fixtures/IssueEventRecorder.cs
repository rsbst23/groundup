using System.Collections.Concurrent;
using GroundUp.Events;
using ProjectTracker.Api.Dtos;

namespace ProjectTracker.Tests.Integration.Fixtures;

/// <summary>
/// Records the issue events the service publishes (GU-92, R1.6), for the whole test host. Tests look for the
/// ids of their own issues, so tests running at the same time do not see each other's events.
/// </summary>
public sealed class IssueEventRecorder
{
    private readonly ConcurrentQueue<(string Kind, Guid IssueId)> _events = new();

    /// <summary>What happened to the issue, in order: <c>created</c>, <c>updated</c>, <c>deleted</c>.</summary>
    public IReadOnlyList<string> For(Guid issueId) => _events.Where(e => e.IssueId == issueId).Select(e => e.Kind).ToList();

    internal void Add(string kind, Guid issueId) => _events.Enqueue((kind, issueId));

    /// <summary>The handler the event bus resolves; it passes each event to the recorder.</summary>
    public sealed class Handler(IssueEventRecorder recorder)
        : IEventHandler<EntityCreatedEvent<IssueDto>>, IEventHandler<EntityUpdatedEvent<IssueDto>>, IEventHandler<EntityDeletedEvent<IssueDto>>
    {
        public Task HandleAsync(EntityCreatedEvent<IssueDto> @event, CancellationToken cancellationToken = default)
        {
            recorder.Add("created", @event.Entity.Id);
            return Task.CompletedTask;
        }

        public Task HandleAsync(EntityUpdatedEvent<IssueDto> @event, CancellationToken cancellationToken = default)
        {
            recorder.Add("updated", @event.Entity.Id);
            return Task.CompletedTask;
        }

        public Task HandleAsync(EntityDeletedEvent<IssueDto> @event, CancellationToken cancellationToken = default)
        {
            recorder.Add("deleted", @event.EntityId);
            return Task.CompletedTask;
        }
    }
}
