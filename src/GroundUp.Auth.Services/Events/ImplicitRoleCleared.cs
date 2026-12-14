using GroundUp.Events;

namespace GroundUp.Auth.Services.Events;

/// <summary>
/// A scope's implicit role was removed (GU-116): only people with a role at the scope have access now.
/// </summary>
public sealed record ImplicitRoleCleared : BaseEvent
{
    /// <summary>The scope's level.</summary>
    public required Guid LevelId { get; init; }

    /// <summary>The scope.</summary>
    public required Guid ScopeId { get; init; }

    /// <summary>The role the parent's members held.</summary>
    public required Guid PreviousRoleId { get; init; }
}
