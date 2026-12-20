using Microsoft.AspNetCore.Http;

namespace GroundUp.Auth.Services;

/// <summary>
/// Abstraction for writing and clearing the authentication cookie.
/// Implementations MUST honour the host's cookie names (<see cref="AuthCookieNaming"/>),
/// <see cref="Configuration.AuthOptions.CookieSecure"/>, and
/// <see cref="Configuration.AuthOptions.CookieSameSite"/>. On an enterprise organization's host
/// (GU-69 part 2) the cookies are always host-only.
/// <para>
/// Implementations MUST derive the cookie's Domain attribute from the
/// <c>auth.application.default-domain</c> system setting:
/// <list type="bullet">
///   <item>If empty → host-only cookie (no Domain attribute set)</item>
///   <item>If a single label (e.g., "localhost") → host-only cookie: browsers refuse such a Domain on
///   subdomain hosts, so each host keeps its own cookie</item>
///   <item>Otherwise (e.g., "sampleapp.com") → Domain = ".sampleapp.com", shared by its subdomains</item>
/// </list>
/// </para>
/// <para>
/// The auth cookie MUST expire when the token it holds expires, so the cookie follows the
/// effective session policy (token lifetime and absolute session cap).
/// </para>
/// </summary>
public interface IAuthCookieWriter
{
    /// <summary>
    /// Writes the authentication cookie to the response. The cookie expires with the token.
    /// </summary>
    /// <param name="httpContext">The current HTTP context.</param>
    /// <param name="token">The JWT token value to store in the cookie.</param>
    /// <exception cref="ArgumentException">The token is null, empty or whitespace.</exception>
    Task WriteAuthCookieAsync(HttpContext httpContext, string token);

    /// <summary>
    /// Clears the authentication cookie from the response.
    /// </summary>
    /// <param name="httpContext">The current HTTP context.</param>
    Task ClearAuthCookieAsync(HttpContext httpContext);

    /// <summary>
    /// Writes the Keycloak id_token to a secondary HttpOnly cookie for use as
    /// <c>id_token_hint</c> during RP-initiated logout. This suppresses Keycloak's
    /// logout confirmation screen.
    /// </summary>
    /// <param name="httpContext">The current HTTP context.</param>
    /// <param name="idToken">The raw Keycloak id_token JWT string.</param>
    Task WriteIdTokenCookieAsync(HttpContext httpContext, string idToken);

    /// <summary>
    /// Clears the id_token cookie from the response.
    /// </summary>
    /// <param name="httpContext">The current HTTP context.</param>
    Task ClearIdTokenCookieAsync(HttpContext httpContext);
}
