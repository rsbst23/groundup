using GroundUp.Events;

namespace GroundUp.Security.Events;

/// <summary>
/// Someone asked for a scope's waiting grant changes to be applied (GU-40, D7, P7). A durable listener applies them in the
/// background on the outbox worker, so the page is not held up.
/// </summary>
public sealed record AccessApplyRequestedEvent : BaseEvent
{
    /// <summary>The scope whose changes are applied.</summary>
    public required Guid ScopeId { get; init; }
}
