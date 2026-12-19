namespace GroundUp.Core.Dtos.Setup;

/// <summary>
/// Request to set the application identity during the setup wizard.
/// Captures the application name and default domain.
/// </summary>
/// <param name="ApplicationName">The display name of the application.</param>
/// <param name="DefaultDomain">The default domain for the application (e.g., "example.com").</param>
public sealed record SetAppIdentityRequest(string? ApplicationName, string? DefaultDomain);

/// <summary>
/// Request to configure the identity provider URLs during the setup wizard.
/// Captures the Keycloak base URLs, the shared realm name and the app's sign-in client.
/// </summary>
/// <param name="PublicBaseUrl">The public-facing Keycloak base URL (used by browsers).</param>
/// <param name="InternalBaseUrl">The internal Keycloak base URL (used by backend services).</param>
/// <param name="SharedRealmName">The Keycloak realm name shared across tenants.</param>
/// <param name="AppClientId">The clientId of the public client the app signs users in with (e.g., "my-app").</param>
public sealed record SetIdentityProviderRequest(
    string? PublicBaseUrl,
    string? InternalBaseUrl,
    string? SharedRealmName,
    string? AppClientId);

/// <summary>
/// Request to bootstrap the Keycloak clients during the setup wizard.
/// Master admin credentials are used once to configure the clients with the API's keys (GU-143)
/// and are never persisted to the database.
/// </summary>
/// <param name="MasterAdminUsername">The Keycloak master realm admin username.</param>
/// <param name="MasterAdminPassword">The Keycloak master realm admin password.</param>
/// <param name="ReplaceProvisioningKey">
/// Replace the provisioning client's key now, even before it is due (it is replaced when due without this).
/// </param>
/// <param name="Immediately">
/// With a replaced provisioning key, remove the old one from the client in this run (a compromised key), instead of
/// at the next run.
/// </param>
public sealed record KeycloakBootstrapRequest(
    string? MasterAdminUsername,
    string? MasterAdminPassword,
    bool ReplaceProvisioningKey = false,
    bool Immediately = false);

/// <summary>
/// Request to create the first super admin user during the setup wizard.
/// The user is provisioned in both Keycloak and the local database.
/// </summary>
/// <param name="Email">The email address for the first admin user.</param>
/// <param name="DisplayName">The display name for the first admin user.</param>
/// <param name="Password">The password for the first admin user.</param>
public sealed record CreateFirstAdminRequest(
    string? Email,
    string? DisplayName,
    string? Password);
