using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services;

/// <summary>
/// A user's effective permissions at a scope, for explanations (GU-103, GU-105).
/// </summary>
/// <param name="IsSystemAdmin">True when the user is a System Admin (allowed everything; no grants are read).</param>
/// <param name="Chain">The scope and every scope above it, or null for an unknown scope or a broken chain (no permissions).</param>
/// <param name="CountedScopes">The scopes whose roles count at the scope (<see cref="CountedScopes"/>); empty without a chain.</param>
/// <param name="Permissions">The effective permissions at the scope.</param>
public sealed record EffectivePermissionsReport(
    bool IsSystemAdmin,
    ScopeChain? Chain,
    IReadOnlyList<ScopeRef> CountedScopes,
    EffectivePermissions Permissions);
