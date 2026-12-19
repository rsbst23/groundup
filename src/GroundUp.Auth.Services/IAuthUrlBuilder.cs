using GroundUp.Core.Results;

namespace GroundUp.Auth.Services;

/// <summary>
/// Builds Keycloak authorization URLs with state, nonce, PKCE, and realm routing.
/// Generates all cryptographic parameters required for secure OAuth2/OIDC flows.
/// </summary>
public interface IAuthUrlBuilder
{
    /// <summary>
    /// Builds a Keycloak authorization URL with state, nonce, PKCE, and realm routing. The request is pushed to the
    /// identity provider first (PAR, GU-143); the URL carries only the client id and the reference it returned.
    /// </summary>
    /// <param name="request">The URL building request containing realm override and redirect URI.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// A successful result containing the authorization URL, state token, nonce, code verifier, and redirect URI;
    /// or a failure result if required configuration (PublicBaseUrl, AppClientId) is missing, or the push failed
    /// (502 <c>IDP_ERROR</c>; nothing is stored then).
    /// </returns>
    Task<OperationResult<AuthUrlResult>> BuildAuthorizationUrlAsync(
        AuthUrlRequest request,
        CancellationToken cancellationToken = default);
}
