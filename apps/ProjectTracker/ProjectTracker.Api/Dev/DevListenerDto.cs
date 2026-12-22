namespace ProjectTracker.Api.Dev;

/// <summary>A durable listener and its planned failures (GU-125, Dev tools).</summary>
/// <param name="Listener">Its stable name, as the outbox stores it.</param>
/// <param name="DisplayName">Its short name.</param>
/// <param name="FailNext">How many of its next deliveries fail on purpose.</param>
public sealed record DevListenerDto(string Listener, string DisplayName, int FailNext);