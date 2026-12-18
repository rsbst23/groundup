namespace GroundUp.Auth.Core;

/// <summary>
/// Keys, defaults and bounds of the enterprise organization settings (GU-69). Shared by the seeder (which defines
/// them) and the services that read them. All are System-level and edited by System Admins only.
/// </summary>
public static class EnterpriseSettingKeys
{
    /// <summary>Who may create an enterprise organization: <see cref="CreationSystemAdmins"/> or <see cref="CreationVerifiedUsers"/>.</summary>
    public const string Creation = "auth.enterprise.creation";

    /// <summary>Only System Admins create enterprise organizations (the default).</summary>
    public const string CreationSystemAdmins = "system-admins";

    /// <summary>Anyone signed in whose identity provider verified their email may create one (self-service).</summary>
    public const string CreationVerifiedUsers = "verified-users";

    /// <summary>The most enterprise organizations the deployment holds, counting those being created.</summary>
    public const string MaxOrganizations = "auth.enterprise.max-organizations";

    /// <summary>Default of <see cref="MaxOrganizations"/>: well below the few hundred realms a Keycloak cluster handles.</summary>
    public const int MaxOrganizationsDefault = 50;

    /// <summary>The most enterprise organizations one person who is not a System Admin may have created (G6).</summary>
    public const string MaxPerCreator = "auth.enterprise.max-per-creator";

    /// <summary>Default of <see cref="MaxPerCreator"/>.</summary>
    public const int MaxPerCreatorDefault = 1;

    /// <summary>The minimum password length of enterprise realms.</summary>
    public const string PasswordMinLength = "auth.enterprise.password-min-length";

    /// <summary>Default of <see cref="PasswordMinLength"/>: NIST SP 800-63B revision 4 for a password used alone.</summary>
    public const int PasswordMinLengthDefault = 15;

    /// <summary>The lowest <see cref="PasswordMinLength"/> allowed (NIST's minimum).</summary>
    public const int PasswordMinLengthMin = 8;

    /// <summary>The highest <see cref="PasswordMinLength"/> allowed.</summary>
    public const int PasswordMinLengthMax = 128;

    /// <summary>
    /// The SMTP password for enterprise realms' email, when the shared realm's SMTP server needs one: Keycloak never
    /// returns the shared realm's password, so it cannot be copied (G2). A secret setting.
    /// </summary>
    public const string SmtpPassword = "auth.enterprise.smtp-password";

    /// <summary>
    /// The shared host's address as people type it (<c>https://example.com</c>; <c>http://localhost:5173</c> in
    /// development). An organization's own address is the same with <c>{slug}.</c> before the host.
    /// </summary>
    public const string PublicUrl = "auth.application.public-url";
}
