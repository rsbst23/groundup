using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A role as listed at a scope (GU-105): one owned there or above, with its owner and whether it is
/// inherited (owned above the scope, so read-only there).
/// </summary>
/// <param name="Id">The role id.</param>
/// <param name="Name">Display name.</param>
/// <param name="Description">Optional description.</param>
/// <param name="RoleType">The category label, kept until GU-105c.</param>
/// <param name="IsBuiltIn">A built-in level Admin.</param>
/// <param name="AssignableLevelKey">The level the role can be assigned at.</param>
/// <param name="OwnerLevelKey">The owner scope's level.</param>
/// <param name="OwnerScopeId">The owner scope.</param>
/// <param name="OwnerName">The owner scope's display name.</param>
/// <param name="IsInherited">Owned above the scope being listed.</param>
/// <param name="IsDefault">The tenant's default role (only when the scope is a tenant).</param>
/// <param name="PolicyCount">Policies attached.</param>
/// <param name="ActiveMemberCount">People holding the role at the scope with an Active membership there.</param>
/// <param name="PendingMemberCount">People holding the role at the scope with a Pending membership there.</param>
public sealed record ScopedRoleDto(
    Guid Id,
    string Name,
    string? Description,
    RoleType RoleType,
    bool IsBuiltIn,
    string AssignableLevelKey,
    string OwnerLevelKey,
    Guid OwnerScopeId,
    string OwnerName,
    bool IsInherited,
    bool IsDefault,
    int PolicyCount,
    int ActiveMemberCount,
    int PendingMemberCount);
