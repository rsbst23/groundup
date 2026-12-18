namespace GroundUp.Auth.Core.Enums;

/// <summary>
/// Which identity provider clients a key signs for (GU-143).
/// </summary>
public enum ClientKeyPurpose
{
    /// <summary>The shared realm's admin client and the app client of the shared realm and of every enterprise realm.</summary>
    KeycloakClients = 0,

    /// <summary>
    /// The master-realm provisioning client (GU-69). It cannot update its own client, so its key is published and
    /// replaced by the setup wizard's <c>keycloak-bootstrap</c> step.
    /// </summary>
    Provisioning = 1
}
