namespace GroundUp.Auth.Core;

/// <summary>
/// Slugs no organization may have (GU-117): an organization's slug is the first segment of its
/// addresses on the shared host (<c>/acme/…</c>) and its subdomain (<c>acme.example.com</c>), so it
/// must not be a path or a host the framework uses. An application adds its own top-level words
/// through <c>AuthOptions.ReservedSlugs</c>.
/// </summary>
public static class AuthReservedSlugs
{
    /// <summary>The framework's reserved slugs, in lower case.</summary>
    public static IReadOnlyList<string> BuiltIn { get; } =
    [
        "api",
        "auth",
        "admin",
        "system",
        "health",
        "setup",
        "ready",
        "swagger",
        "s"
    ];
}
