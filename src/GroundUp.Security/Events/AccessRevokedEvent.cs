using GroundUp.Events;

namespace GroundUp.Security.Events;

/// <summary>A grant was removed (GU-40). Published in the change's transaction.</summary>
public sealed record AccessRevokedEvent : BaseEvent
{
    /// <summary>The grant.</summary>
    public required Guid GrantId { get; init; }

    /// <summary>The item's type.</summary>
    public required string ItemType { get; init; }

    /// <summary>The item.</summary>
    public required Guid ItemId { get; init; }

    /// <summary>The item's scope.</summary>
    public required Guid ScopeId { get; init; }

    /// <summary>The role.</summary>
    public required Guid RoleId { get; init; }

    /// <summary>The policy.</summary>
    public required Guid PolicyId { get; init; }

    /// <summary>True when the change waits to be applied (Deferred).</summary>
    public required bool Deferred { get; init; }
}
