namespace ProjectTracker.Api.Dev;

/// <summary>The Dev tools' view of the outbox (GU-125): whether delivery is paused, and each durable listener.</summary>
/// <param name="Paused">Whether the worker is paused.</param>
/// <param name="Listeners">The app's durable listeners.</param>
public sealed record DevEventsDto(bool Paused, IReadOnlyList<DevListenerDto> Listeners);