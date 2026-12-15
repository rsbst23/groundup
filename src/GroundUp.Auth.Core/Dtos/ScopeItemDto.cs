namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// One scope as the session endpoints show it (GU-105).
/// </summary>
/// <param name="LevelKey">The level key (for example "tenant").</param>
/// <param name="ScopeId">The scope id (for a tenant, the tenant id).</param>
/// <param name="Name">Display name.</param>
/// <param name="Key">
/// The scope's key at its level, for addresses (GU-117): an organization's slug, a project's key; null
/// for System and for levels without keys.
/// </param>
public record ScopeItemDto(string LevelKey, Guid ScopeId, string Name, string? Key = null);
