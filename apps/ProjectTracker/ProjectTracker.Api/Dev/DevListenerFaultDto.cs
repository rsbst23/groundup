namespace ProjectTracker.Api.Dev;

/// <summary>A request to fail a listener's next deliveries (GU-125, Dev tools).</summary>
/// <param name="Listener">The listener's stable name.</param>
/// <param name="Count">How many (0 clears, at most 10).</param>
public sealed record DevListenerFaultDto(string Listener, int Count);