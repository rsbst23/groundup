using GroundUp.Core.Dtos.Setup;

namespace GroundUp.Core.Abstractions;

/// <summary>
/// The API's client keys as the setup wizard needs them (GU-143 design §9). The wizard lives in GroundUp.Services and
/// cannot reference the auth module, so the auth module implements this: it makes sure usable keys exist, hands over
/// the public keys each Keycloak client must carry, and is told when the wizard has written them. Not registered
/// without the auth module; then the wizard cannot configure Keycloak clients.
/// </summary>
public interface ISetupClientKeys
{
    /// <summary>
    /// Makes sure the Keycloak clients and the provisioning client each have an Active key that can sign (creating the
    /// first, or replacing one that cannot be decrypted, G3), creates a New provisioning key when it is due or
    /// <paramref name="replaceProvisioningKey"/> asks, and returns the public keys to write. With
    /// <paramref name="immediately"/>, the provisioning client's set leaves out the key being replaced.
    /// </summary>
    Task<SetupClientKeySets> PrepareAsync(bool replaceProvisioningKey, bool immediately, CancellationToken cancellationToken = default);

    /// <summary>
    /// After the wizard wrote the keys: activates a New provisioning key and retires the provisioning keys the client
    /// no longer carries.
    /// </summary>
    Task CompleteAsync(CancellationToken cancellationToken = default);
}