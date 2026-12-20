using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Services;

/// <summary>
/// Abstraction for external identity provider operations (e.g., Keycloak, Auth0, Azure AD).
/// Defines the contract for OAuth2/OIDC code exchange, token validation, and user info retrieval.
/// This is a stub interface — Phase 10 implements against Keycloak.
/// </summary>
public interface IIdentityProviderService
{
    /// <summary>
    /// Exchanges an authorization code for tokens from the external identity provider.
    /// </summary>
    /// <param name="code">The authorization code received from the OAuth2 callback.</param>
    /// <param name="redirectUri">The redirect URI used in the original authorization request.</param>
    /// <param name="realm">The optional realm/tenant identifier for multi-tenant identity providers.</param>
    /// <param name="clientId">The optional client ID to use for the token request. When null, the implementation uses its configured default client ID.</param>
    /// <param name="codeVerifier">The optional PKCE code verifier. When non-null, the request includes the code_verifier parameter for PKCE validation.</param>
    /// <returns>The token response containing access token, refresh token, and ID token; or null on failure.</returns>
    Task<TokenResponseDto?> ExchangeCodeForTokensAsync(string code, string redirectUri, string? realm = null, string? clientId = null, string? codeVerifier = null);

    /// <summary>
    /// Pushes an authorization request to the identity provider (PAR, RFC 9126, GU-143), server to server and
    /// authenticated as the app client, and returns the reference the authorization URL carries instead of the
    /// parameters. The parameters hold the state, nonce and PKCE challenge: implementations never log them.
    /// </summary>
    /// <param name="realm">The realm (the shared realm, or an enterprise organization's).</param>
    /// <param name="parameters">The authorization request, including <c>client_id</c>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The <c>request_uri</c>, or 502 <c>IDP_ERROR</c> when the identity provider refused or could not be reached.</returns>
    Task<OperationResult<PushedAuthorizationRequestDto>> PushAuthorizationRequestAsync(
        string realm, IReadOnlyDictionary<string, string> parameters, CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates a token issued by the external identity provider.
    /// </summary>
    /// <param name="token">The token string to validate.</param>
    /// <returns>True if the token is valid; otherwise false.</returns>
    Task<bool> ValidateTokenAsync(string token);

    /// <summary>
    /// Retrieves user information from the external identity provider using an access token.
    /// </summary>
    /// <param name="accessToken">A valid access token for the identity provider's userinfo endpoint.</param>
    /// <param name="realm">
    /// The realm that issued the token (GU-69 part 2): the sign-in flow's realm. Null for the shared realm.
    /// </param>
    /// <returns>The external user information if available; otherwise null.</returns>
    Task<ExternalUserInfo?> GetUserInfoAsync(string accessToken, string? realm = null);
}
