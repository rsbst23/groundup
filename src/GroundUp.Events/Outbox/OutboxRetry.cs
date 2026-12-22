namespace GroundUp.Events.Outbox;

/// <summary>How long a failed delivery waits before its next attempt (GU-125).</summary>
public static class OutboxRetry
{
    /// <summary>The wait after the first failure.</summary>
    public static readonly TimeSpan First = TimeSpan.FromSeconds(5);

    /// <summary>The longest wait.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromHours(1);

    /// <summary>
    /// The wait after <paramref name="failedAttempts"/> failures: 5 seconds, doubling each time, at most an hour, then
    /// spread by ±20% (<paramref name="jitter"/> from 0 to 1) so deliveries that failed together do not retry together.
    /// </summary>
    public static TimeSpan Delay(int failedAttempts, double jitter)
    {
        var doublings = Math.Clamp(failedAttempts - 1, 0, 30);
        var seconds = Math.Min(First.TotalSeconds * Math.Pow(2, doublings), Longest.TotalSeconds);
        var spread = 0.8 + 0.4 * Math.Clamp(jitter, 0, 1);
        return TimeSpan.FromSeconds(seconds * spread);
    }
}