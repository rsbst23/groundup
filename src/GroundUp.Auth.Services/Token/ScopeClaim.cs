namespace GroundUp.Auth.Services.Token;

/// <summary>
/// The optional session-scope claim (GU-105): <c>scp</c> = <c>{levelKey}:{scopeId}</c>, written only
/// when the current scope is below the tenant (a workspace, for example). The token's <c>tid</c> is
/// always the scope's owning tenant. Set by <c>POST /auth/set-scope</c>, kept by refresh, and
/// cleared by set-tenant.
/// </summary>
public static class ScopeClaim
{
    /// <summary>The claim type.</summary>
    public const string Type = "scp";

    /// <summary>The claim value for a scope.</summary>
    /// <param name="levelKey">The scope's level key.</param>
    /// <param name="scopeId">The scope.</param>
    public static string Format(string levelKey, Guid scopeId) => $"{levelKey}:{scopeId}";

    /// <summary>
    /// Reads a claim value. False for null, empty or malformed values (no colon, empty key, or an id
    /// that is not a non-empty GUID).
    /// </summary>
    /// <param name="value">The claim value.</param>
    /// <param name="levelKey">The level key, when parsed.</param>
    /// <param name="scopeId">The scope id, when parsed.</param>
    public static bool TryParse(string? value, out string levelKey, out Guid scopeId)
    {
        levelKey = string.Empty;
        scopeId = Guid.Empty;
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        var separator = value.LastIndexOf(':');
        if (separator <= 0
            || !Guid.TryParse(value.AsSpan(separator + 1), out var id)
            || id == Guid.Empty)
        {
            return false;
        }

        levelKey = value[..separator];
        scopeId = id;
        return true;
    }
}
