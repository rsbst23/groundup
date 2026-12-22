using GroundUp.Events;

namespace GroundUp.Tests.Unit.Events.Outbox;

/// <summary>A DTO with an id, as an app's.</summary>
public sealed record WidgetDto(Guid Id, string Name);

/// <summary>An event of the tests' own.</summary>
public sealed record WidgetShipped : BaseEvent
{
    public required string Carrier { get; init; }
}

/// <summary>A durable listener that records what it got and can be told to throw.</summary>
public sealed class RecordingDurableListener : IDurableEventHandler<EntityCreatedEvent<WidgetDto>>
{
    public List<EntityCreatedEvent<WidgetDto>> Received { get; } = [];

    public Exception? Throw { get; set; }

    public Func<CancellationToken, Task>? Before { get; set; }

    /// <summary>The delivery context during the last call.</summary>
    public EventDeliveryInfo? Seen { get; private set; }

    public async Task HandleAsync(EntityCreatedEvent<WidgetDto> @event, CancellationToken cancellationToken = default)
    {
        Seen = EventDelivery.Current;
        if (Before is not null)
            await Before(cancellationToken);
        if (Throw is not null)
            throw Throw;
        Received.Add(@event);
    }
}

/// <summary>A second durable listener of the same event.</summary>
public sealed class OtherDurableListener : IDurableEventHandler<EntityCreatedEvent<WidgetDto>>
{
    public int Calls { get; private set; }

    public Task HandleAsync(EntityCreatedEvent<WidgetDto> @event, CancellationToken cancellationToken = default)
    {
        Calls++;
        return Task.CompletedTask;
    }
}

/// <summary>A clock the tests move.</summary>
public sealed class ManualTime(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}