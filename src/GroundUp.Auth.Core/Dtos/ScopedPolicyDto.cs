namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A policy as listed at a scope (GU-105): one owned there or above, with its owner and whether it is
/// inherited (owned above the scope, so read-only there).
/// </summary>
/// <param name="Id">The policy id.</param>
/// <param name="Name">Display name.</param>
/// <param name="Description">Optional description.</param>
/// <param name="PermissionKeys">The keys it allows, sorted.</param>
/// <param name="DeniedKeys">The keys it denies, sorted.</param>
/// <param name="RoleCount">Roles it is attached to, owned at the scope or above.</param>
/// <param name="OwnerLevelKey">The owner scope's level.</param>
/// <param name="OwnerScopeId">The owner scope.</param>
/// <param name="OwnerName">The owner scope's display name.</param>
/// <param name="IsInherited">Owned above the scope being listed.</param>
public sealed record ScopedPolicyDto(
    Guid Id,
    string Name,
    string? Description,
    IReadOnlyList<string> PermissionKeys,
    IReadOnlyList<string> DeniedKeys,
    int RoleCount,
    string OwnerLevelKey,
    Guid OwnerScopeId,
    string OwnerName,
    bool IsInherited);
