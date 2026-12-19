namespace GroundUp.Core.Dtos.Setup;

/// <summary>
/// The public keys the setup wizard writes into the Keycloak clients (GU-143), as JWKS documents (<c>{"keys":[...]}</c>).
/// </summary>
/// <param name="ClientsJwks">For the shared realm's admin client and app client.</param>
/// <param name="ProvisioningJwks">For the master-realm provisioning client.</param>
public sealed record SetupClientKeySets(string ClientsJwks, string ProvisioningJwks);