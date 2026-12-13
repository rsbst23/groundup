using System.IdentityModel.Tokens.Jwt;
using System.Text;
using GroundUp.Auth.Services;
using GroundUp.Core.Results;
using Microsoft.IdentityModel.Tokens;

namespace GroundUp.Auth.Tests.Common.Fixtures;

/// <summary>
/// ID token validator for tests without an identity provider. The real Keycloak validator fetches the
/// realm's JWKS; tokens from <see cref="GroundUpAuthWebApplicationFactory{TEntryPoint, TContext}.GenerateFakeIdToken"/>
/// are signed with a test key and checked here the same way: signature, issuer, audience, expiry and nonce.
/// </summary>
public sealed class TestIdTokenValidator : IIdTokenValidator
{
    /// <summary>The HMAC key test ID tokens are signed with.</summary>
    public const string SigningKey = "fake-key-for-id-token-testing-minimum-32-bytes!";

    /// <summary>The issuer of test ID tokens.</summary>
    public const string Issuer = "http://keycloak.test/realms/test-realm";

    /// <summary>The audience of test ID tokens (the test app client).</summary>
    public const string Audience = "test-app";

    /// <inheritdoc />
    public Task<OperationResult<ValidatedIdToken>> ValidateAsync(
        string? idToken,
        string expectedNonce,
        string? realm,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(idToken))
        {
            return Task.FromResult(OperationResult<ValidatedIdToken>.Fail("missing", 401, IdTokenErrorCodes.Invalid));
        }

        JwtSecurityToken jwt;
        try
        {
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            handler.ValidateToken(idToken, new TokenValidationParameters
            {
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
                ValidIssuer = Issuer,
                ValidAudience = Audience,
                ValidateLifetime = true,
                RequireSignedTokens = true
            }, out var validated);
            jwt = (JwtSecurityToken)validated;
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException)
        {
            return Task.FromResult(OperationResult<ValidatedIdToken>.Fail("invalid", 401, IdTokenErrorCodes.Invalid));
        }

        var nonce = jwt.Claims.FirstOrDefault(c => c.Type == "nonce")?.Value;
        if (!string.Equals(nonce, expectedNonce, StringComparison.Ordinal))
        {
            return Task.FromResult(OperationResult<ValidatedIdToken>.Fail("nonce", 400, IdTokenErrorCodes.NonceMismatch));
        }

        DateTimeOffset? authTime = long.TryParse(jwt.Claims.FirstOrDefault(c => c.Type == "auth_time")?.Value, out var s)
            ? DateTimeOffset.FromUnixTimeSeconds(s)
            : null;
        return Task.FromResult(OperationResult<ValidatedIdToken>.Ok(new ValidatedIdToken(jwt.Subject, authTime)));
    }
}