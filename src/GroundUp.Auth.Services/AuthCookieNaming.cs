using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services.Configuration;

namespace GroundUp.Auth.Services;

/// <summary>
/// The sign-in cookies a host uses (GU-69 part 2).
/// </summary>
/// <param name="Token">The cookie holding GroundUp's token.</param>
/// <param name="IdToken">The cookie holding the identity provider's ID token, kept for sign-out.</param>
/// <param name="HostOnly">True when the cookies never get a <c>Domain</c>, so only this host receives them.</param>
public readonly record struct AuthCookieNames(string Token, string IdToken, bool HostOnly);

/// <summary>
/// Chooses the sign-in cookies for the request's host (GU-69 part 2). The shared host and standard organizations'
/// subdomains use <see cref="AuthOptions.CookieName"/> and <see cref="AuthOptions.IdTokenCookieName"/>, shared across
/// the default domain's subdomains. An enterprise organization's host signs in through its own realm, so it uses
/// host-only cookies with names of its own: signing in there neither replaces nor reads the shared session, and the
/// shared cookie the browser also sends there (its <c>Domain</c> covers every subdomain) is never read. With
/// <see cref="AuthOptions.CookieSecure"/> the names get the <c>__Host-</c> prefix, so browsers accept them only
/// host-only, on path <c>/</c> and over HTTPS, and no other subdomain can set one.
/// </summary>
public static class AuthCookieNaming
{
    /// <summary>The prefix browsers enforce as host-only, path <c>/</c> and Secure.</summary>
    public const string HostPrefix = "__Host-";

    /// <summary>
    /// The cookies for a host.
    /// </summary>
    /// <param name="hostTenant">The organization the host names (<see cref="HostResolvedTenant.Tenant"/>), or null.</param>
    /// <param name="options">The auth options.</param>
    public static AuthCookieNames For(TenantDto? hostTenant, AuthOptions options)
    {
        if (string.IsNullOrEmpty(hostTenant?.RealmName))
        {
            return new AuthCookieNames(options.CookieName, options.IdTokenCookieName, HostOnly: false);
        }

        var prefix = options.CookieSecure ? HostPrefix : string.Empty;
        return new AuthCookieNames(
            prefix + options.EnterpriseCookieName,
            prefix + options.EnterpriseIdTokenCookieName,
            HostOnly: true);
    }
}
