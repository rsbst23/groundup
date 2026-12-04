namespace GroundUp.Core.Scopes;

/// <summary>
/// Keys of the levels GroundUp registers itself. Applications add their own with <c>AddGroundUpScopes</c>.
/// </summary>
public static class ScopeLevelKeys
{
    /// <summary>The root level. Always registered; it has exactly one scope.</summary>
    public const string System = "system";

    /// <summary>The tenant level. Registered unless the application opts out (no multi-tenancy).</summary>
    public const string Tenant = "tenant";
}
