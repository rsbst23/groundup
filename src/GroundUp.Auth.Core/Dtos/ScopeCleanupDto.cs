namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// What deleting a scope's access data removed (GU-105), for events and cache eviction afterwards.
/// </summary>
/// <param name="RemovedAssignments">The role assignments removed, at the scope and below it.</param>
/// <param name="RoleIds">The roles the scope owned, deleted.</param>
/// <param name="PolicyIds">The policies the scope owned, deleted.</param>
public sealed record ScopeCleanupDto(
    IReadOnlyList<UserRoleDto> RemovedAssignments,
    IReadOnlyList<Guid> RoleIds,
    IReadOnlyList<Guid> PolicyIds)
{
    /// <summary>The users whose memberships or roles were removed.</summary>
    public IReadOnlyList<Guid> UserIds => RemovedAssignments.Select(a => a.UserId).Distinct().ToList();
}
