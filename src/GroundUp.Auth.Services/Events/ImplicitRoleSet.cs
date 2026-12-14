using GroundUp.Events;

namespace GroundUp.Auth.Services.Events;

/// <summary>
/// A scope's implicit role was set or changed (GU-116): every member of the parent scope now holds
/// <see cref="RoleId"/> at the scope.
/// </summary>
public sealed record ImplicitRoleSet : BaseEvent
{
    /// <summary>The scope's level.</summary>
    public required Guid LevelId { get; init; }

    /// <summary>The scope.</summary>
    public required Guid ScopeId { get; init; }

    /// <summary>The role the parent's members now hold.</summary>
    public required Guid RoleId { get; init; }

    /// <summary>The role they held before, or null when the scope had none.</summary>
    public Guid? PreviousRoleId { get; init; }
}
