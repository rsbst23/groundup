namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A policy of the current tenant with its permissions and the roles using it (GU-96).
/// </summary>
/// <param name="Id">The policy id.</param>
/// <param name="Name">The policy name.</param>
/// <param name="Description">An optional description.</param>
/// <param name="Permissions">The permissions of the policy with their effect (Allow or Deny, GU-103), sorted by key.</param>
/// <param name="Roles">The roles of the tenant that use the policy, sorted by name.</param>
/// <param name="OwnerScopeId">
/// The scope that owns the policy (GU-105); a client compares it with the current scope to show a
/// policy owned above as read-only. Null when not known.
/// </param>
public sealed record PolicyDetailDto(
    Guid Id,
    string Name,
    string? Description,
    List<PolicyPermissionEntryDto> Permissions,
    List<EntityRefDto> Roles,
    Guid? OwnerScopeId = null);
