namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// The session's current scope in <c>GET /auth/me</c> (GU-105): where the user is, and the scopes
/// above it so a client can show breadcrumbs.
/// </summary>
/// <param name="LevelKey">The current scope's level key.</param>
/// <param name="ScopeId">The current scope.</param>
/// <param name="Name">Its display name.</param>
/// <param name="Chain">The scopes above it, most specific first, ending at System.</param>
public record SessionScopeDto(string LevelKey, Guid ScopeId, string Name, IReadOnlyList<ScopeItemDto> Chain);
