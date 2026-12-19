namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// An enterprise realm's session times (GU-69), from the organization's resolved <c>auth.session.*</c> settings.
/// </summary>
/// <param name="SsoSessionIdleSeconds">Keycloak signs a person out of the realm after this long without activity: the token lifetime.</param>
/// <param name="SsoSessionMaxSeconds">The longest a realm session lasts: the absolute session lifetime.</param>
/// <param name="AccessTokenSeconds">The lifetime of the realm's access tokens: the token lifetime.</param>
public sealed record RealmSessionSpec(int SsoSessionIdleSeconds, int SsoSessionMaxSeconds, int AccessTokenSeconds);

/// <summary>
/// The settings GroundUp keeps in step on an enterprise realm after it exists (design §9a).
/// </summary>
/// <param name="PasswordMinLength">The minimum password length (<c>auth.enterprise.password-min-length</c>).</param>
/// <param name="Session">The session times.</param>
public sealed record EnterpriseRealmSettings(int PasswordMinLength, RealmSessionSpec Session);

/// <summary>
/// A new enterprise organization's realm (GU-69). Everything else about the realm (lockout, email verification,
/// events, refresh token rotation) is the provisioner's fixed secure default.
/// </summary>
/// <param name="RealmName">The realm's name (<see cref="EnterpriseRealmNames.For"/>).</param>
/// <param name="DisplayName">The organization's name.</param>
/// <param name="Settings">Password length and session times.</param>
/// <param name="SmtpPassword">
/// The SMTP password for the realm's email, when the shared realm's SMTP server needs one (Keycloak never returns it,
/// so it cannot be copied); null to create the realm without it.
/// </param>
public sealed record EnterpriseRealmSpec(string RealmName, string DisplayName, EnterpriseRealmSettings Settings, string? SmtpPassword = null);

/// <summary>
/// The app client of an enterprise realm (GU-69): the organization's addresses only, exactly.
/// </summary>
/// <param name="ClientId">The client id (the shared realm's app client id, so GroundUp needs no per-realm id).</param>
/// <param name="RedirectUris">Sign-in callback addresses.</param>
/// <param name="PostLogoutRedirectUris">Addresses Keycloak may return to after sign-out.</param>
/// <param name="WebOrigins">Allowed browser origins.</param>
/// <param name="PublishedKeys">
/// The API's published client keys (GU-143): the client authenticates the API with <c>private_key_jwt</c> against them.
/// </param>
public sealed record AppClientSpec(
    string ClientId,
    IReadOnlyList<string> RedirectUris,
    IReadOnlyList<string> PostLogoutRedirectUris,
    IReadOnlyList<string> WebOrigins,
    IReadOnlyList<JsonWebKeyDto> PublishedKeys);
