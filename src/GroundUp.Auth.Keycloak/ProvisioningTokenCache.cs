using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Keycloak;

/// <summary>
/// Tokens of the provisioning client (GU-69): the master-realm service account whose only role is
/// <c>create-realm</c>, which administers the enterprise realms it creates. Kept apart from the shared
/// realm's admin token so only the provisioner and the client key publisher use it. Its assertions are signed with
/// the provisioning client's own key (GU-143, D10).
/// </summary>
internal sealed class ProvisioningTokenCache : IDisposable
{
    /// <summary>Keycloak's master realm, where the provisioning client lives.</summary>
    internal const string MasterRealm = "master";

    private readonly AdminTokenCache _inner;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProvisioningTokenCache"/> class.
    /// </summary>
    public ProvisioningTokenCache(
        IOptionsMonitor<KeycloakOptions> options,
        KeycloakClientAuthentication authentication,
        ILogger<AdminTokenCache> logger)
    {
        _inner = new AdminTokenCache(options, authentication, logger, "provisioning",
            o => new AdminTokenCache.Credential(MasterRealm, o.ProvisioningClientId, ClientKeyPurpose.Provisioning));
    }

    /// <summary>A valid provisioning token, or null when the credential is not configured or Keycloak refused it.</summary>
    public Task<string?> GetTokenAsync(CancellationToken ct) => _inner.GetTokenAsync(ct);

    /// <summary>
    /// Drops the cached token. Call it after creating a realm: Keycloak gives this client that realm's admin roles, and
    /// only a token issued afterwards carries them (verified against Keycloak 26.3, GU-69 risk R1).
    /// </summary>
    public void Invalidate() => _inner.Invalidate();

    /// <inheritdoc />
    public void Dispose() => _inner.Dispose();
}