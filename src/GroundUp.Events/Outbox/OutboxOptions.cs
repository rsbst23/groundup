namespace GroundUp.Events.Outbox;

/// <summary>How the outbox stores and delivers events (GU-125). Set with <see cref="EventsOptions.UseOutbox"/>.</summary>
public sealed class OutboxOptions
{
    private readonly HashSet<Type> _skipped = [];

    /// <summary>How long the worker waits between rounds when nothing woke it. Default 1 second.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>How many deliveries the worker takes from each outbox in one round. Default 20.</summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>How many times a delivery is tried before it is Failed. Default 10.</summary>
    public int MaxAttempts { get; set; } = 10;

    /// <summary>How long a taken delivery stays locked; a copy of the app that stopped mid-delivery leaves it to expire. Default 5 minutes.</summary>
    public TimeSpan Lease { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>How long Delivered events are kept. Default 30 days; Failed ones are kept until retried or dismissed.</summary>
    public TimeSpan Retention { get; set; } = TimeSpan.FromDays(30);

    /// <summary>How often the worker deletes Delivered events older than <see cref="Retention"/>. Default 1 hour.</summary>
    public TimeSpan RetentionSweepInterval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Which events are stored. Default <see cref="OutboxStoring.Listened"/>.</summary>
    public OutboxStoring Store { get; set; } = OutboxStoring.Listened;

    /// <summary>
    /// Whether the worker runs on its own in the background. Default true; a test host sets false and calls
    /// <see cref="IOutboxDispatcher.DeliverDueAsync"/> itself.
    /// </summary>
    public bool RunInBackground { get; set; } = true;

    /// <summary>
    /// Leaves <typeparamref name="TEvent"/> out when storing every event (<see cref="OutboxStoring.All"/>). An event with
    /// a durable listener is always stored: its listener needs it.
    /// </summary>
    public OutboxOptions Skip<TEvent>() where TEvent : IEvent
    {
        _skipped.Add(typeof(TEvent));
        return this;
    }

    /// <summary>Whether <paramref name="eventType"/> was left out with <see cref="Skip{TEvent}"/>.</summary>
    public bool IsSkipped(Type eventType) => _skipped.Contains(eventType);
}