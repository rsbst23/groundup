namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// What an identity provider returned for a pushed authorization request (PAR, RFC 9126, GU-143): a reference to the
/// request it now holds. The browser carries only this reference, so the request cannot be read or altered on the way.
/// </summary>
/// <param name="RequestUri">The <c>request_uri</c> to send in the authorization URL. Used once.</param>
/// <param name="ExpiresInSeconds">How long the identity provider keeps the request.</param>
public sealed record PushedAuthorizationRequestDto(string RequestUri, int ExpiresInSeconds);
