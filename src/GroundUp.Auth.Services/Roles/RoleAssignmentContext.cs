using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services.Roles;

/// <summary>
/// What an <see cref="IRoleAssignmentRule"/> is asked to judge: who grants or removes which role, for
/// whom, at which scope, and how.
/// </summary>
/// <param name="CallerUserId">Who is making the change.</param>
/// <param name="TargetUserId">Who receives or loses the role (<see cref="Guid.Empty"/> when not known yet, for example when an invitation is created).</param>
/// <param name="Role">The role.</param>
/// <param name="TenantId">The scope id, kept for rules written before GU-105 (a tenant id, or the System scope id).</param>
/// <param name="Change">Assign or remove.</param>
/// <param name="Source">How the role is being granted.</param>
/// <param name="Scope">The scope the role is assigned at (GU-105).</param>
public sealed record RoleAssignmentContext(
    Guid CallerUserId,
    Guid TargetUserId,
    RoleDto Role,
    Guid TenantId,
    RoleChange Change,
    RoleAssignmentSource Source,
    ScopeRef Scope);
