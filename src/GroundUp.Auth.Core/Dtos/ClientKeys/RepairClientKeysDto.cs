namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A System Admin's repair of the Keycloak clients after setup (GU-143): signed in once to Keycloak's master realm, it
/// does what the setup step <c>keycloak-bootstrap</c> does. For keys out of step with Keycloak (G2), a lost master key
/// (G3), and replacing the provisioning client's key (D10). The credentials are used for this request only: never
/// stored, never logged.
/// </summary>
/// <param name="MasterAdminUsername">A Keycloak master-realm administrator.</param>
/// <param name="MasterAdminPassword">Their password.</param>
/// <param name="ReplaceProvisioningKey">Gives the provisioning client a new key; the old one stays on it until the next repair.</param>
/// <param name="Immediately">With <paramref name="ReplaceProvisioningKey"/>, removes the old provisioning key in the same run (a compromised key).</param>
public sealed record RepairClientKeysDto(
    string? MasterAdminUsername,
    string? MasterAdminPassword,
    bool ReplaceProvisioningKey = false,
    bool Immediately = false)
{
    /// <summary>Never prints the password (records print every member by default).</summary>
    public override string ToString()
        => $"{nameof(RepairClientKeysDto)} {{ MasterAdminUsername = {MasterAdminUsername}, MasterAdminPassword = ***, ReplaceProvisioningKey = {ReplaceProvisioningKey}, Immediately = {Immediately} }}";
}
