using System.Collections.Concurrent;
using System.Diagnostics;

namespace GroundUp.Tests.Common.Diagnostics;

/// <summary>
/// Records every finished span of the listed sources (GU-123), for tests of what reaches the traces. A listener is
/// process-wide and test classes run in parallel, so look spans up by the correlation ID a request sent: its span carries
/// it as <c>groundup.correlation_id</c>, and its children share that span's trace ID.
/// </summary>
public sealed class ActivityCapture : IDisposable
{
    private readonly ConcurrentQueue<Activity> _activities = new();
    private readonly ActivityListener _listener;

    /// <summary>Starts recording the spans of <paramref name="sources"/> (by name).</summary>
    public ActivityCapture(params string[] sources)
    {
        var names = sources.ToHashSet(StringComparer.Ordinal);
        _listener = new ActivityListener
        {
            ShouldListenTo = source => names.Contains(source.Name),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => _activities.Enqueue(activity),
        };
        ActivitySource.AddActivityListener(_listener);
    }

    /// <summary>Every finished span so far.</summary>
    public IReadOnlyList<Activity> All => [.. _activities];

    /// <summary>The finished spans of the trace whose span is tagged with <paramref name="correlationId"/>; empty when there is none yet.</summary>
    public IReadOnlyList<Activity> ForCorrelation(string correlationId)
    {
        var tagged = _activities.FirstOrDefault(a => a.GetTagItem("groundup.correlation_id") as string == correlationId);
        return tagged is null ? [] : _activities.Where(a => a.TraceId == tagged.TraceId).ToList();
    }

    /// <inheritdoc />
    public void Dispose() => _listener.Dispose();
}
