namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// The scope an address names (GU-117, <c>GET /api/scopes/resolve</c>), with the scopes above it so a
/// client can show where it is and build links.
/// </summary>
/// <param name="Scope">The scope, with its key.</param>
/// <param name="Chain">The scopes above it, most specific first, ending at System.</param>
public sealed record ResolvedScopeDto(ScopeItemDto Scope, IReadOnlyList<ScopeItemDto> Chain);
