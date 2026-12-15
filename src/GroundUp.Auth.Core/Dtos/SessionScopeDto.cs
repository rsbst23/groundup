namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// The session's current scope in <c>GET /auth/me</c> (GU-105): where the user is, and the scopes
/// above it so a client can show breadcrumbs.
/// </summary>
/// <param name="LevelKey">The current scope's level key.</param>
/// <param name="ScopeId">The current scope.</param>
/// <param name="Name">Its display name.</param>
/// <param name="Chain">The scopes above it, most specific first, ending at System.</param>
/// <param name="ImplicitRole">
/// The role the user holds here as a member of the parent scope (GU-116), with the parent; null when
/// the scope has no implicit role or the user does not qualify for it.
/// </param>
/// <param name="Key">The current scope's key at its level (GU-117); null for System and levels without keys.</param>
public record SessionScopeDto(
    string LevelKey,
    Guid ScopeId,
    string Name,
    IReadOnlyList<ScopeItemDto> Chain,
    ImplicitRoleDto? ImplicitRole = null,
    string? Key = null);
