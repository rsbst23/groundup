namespace GroundUp.Core.Configuration;

/// <summary>
/// Configuration options for the setup wizard endpoints.
/// Bound from the "GroundUp:Setup" configuration section.
/// </summary>
public sealed class SetupOptions
{
    /// <summary>
    /// The configuration section name this class binds to.
    /// </summary>
    public const string SectionName = "GroundUp:Setup";

    /// <summary>
    /// Maximum allowed request body size in bytes for setup endpoints.
    /// Defaults to 65536 (64 KB). Minimum enforced floor is 4096 bytes.
    /// </summary>
    public int MaxRequestBodyBytes { get; set; } = 65536;

    /// <summary>
    /// Rate limiting options for setup endpoints.
    /// </summary>
    public SetupRateLimitOptions RateLimit { get; set; } = new();

    /// <summary>
    /// The Keycloak names the setup wizard uses (GU-115): chosen by the application, never by GroundUp.
    /// </summary>
    public SetupKeycloakOptions Keycloak { get; set; } = new();
}

/// <summary>
/// Bound from the "GroundUp:Setup:Keycloak" configuration section.
/// </summary>
public sealed class SetupKeycloakOptions
{
    /// <summary>
    /// The clientId of the service-account client the wizard creates in the realm for GroundUp's admin
    /// calls (for example <c>my-app-admin</c>). Required: the application names it.
    /// </summary>
    public string AdminClientId { get; set; } = string.Empty;

    /// <summary>
    /// The clientId of the service-account client the wizard creates in Keycloak's master realm for creating
    /// enterprise organizations' realms (GU-69), for example <c>my-app-provisioning</c>. Its only role is
    /// <c>create-realm</c>; Keycloak gives it admin rights over the realms it creates and no others. Optional:
    /// empty skips it, and creating an enterprise organization is then not configured.
    /// </summary>
    public string ProvisioningClientId { get; set; } = string.Empty;
}

/// <summary>
/// Rate limiting configuration for setup wizard endpoints.
/// Bound from the "GroundUp:Setup:RateLimit" configuration section.
/// Uses a fixed-window strategy per remote IP address.
/// </summary>
public sealed class SetupRateLimitOptions
{
    /// <summary>
    /// The configuration section name this class binds to.
    /// </summary>
    public const string SectionName = "GroundUp:Setup:RateLimit";

    /// <summary>
    /// Maximum number of requests allowed per window. Defaults to 30.
    /// </summary>
    public int RequestsPerWindow { get; set; } = 30;

    /// <summary>
    /// Duration of the rate limit window in seconds. Defaults to 60.
    /// </summary>
    public int WindowSeconds { get; set; } = 60;
}

/// <summary>
/// Configuration options for the setup transaction log rotation.
/// Bound from the "GroundUp:SetupTransactionLog" configuration section.
/// </summary>
public sealed class SetupTransactionLogOptions
{
    /// <summary>
    /// The configuration section name this class binds to.
    /// </summary>
    public const string SectionName = "GroundUp:SetupTransactionLog";

    /// <summary>
    /// Maximum number of transaction log rows to retain.
    /// Rows exceeding this count are rotated (oldest first), except rows
    /// in a pending stage which are never auto-deleted.
    /// Defaults to 1000.
    /// </summary>
    public int MaxRowCount { get; set; } = 1000;
}
