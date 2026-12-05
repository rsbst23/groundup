namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// Request to select the session's current scope (GU-105), for example a workspace inside the
/// current tenant. For a tenant itself, the scope id is the tenant id (the same as set-tenant).
/// </summary>
/// <param name="LevelKey">The scope's level key (for example "workspace").</param>
/// <param name="ScopeId">The scope.</param>
public record SetScopeRequestDto(string LevelKey, Guid ScopeId);
