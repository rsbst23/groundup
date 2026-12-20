using System.Globalization;
using GroundUp.Auth.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Enums;
using GroundUp.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Data.Postgres.Seeders;

/// <summary>
/// Seeds auth module system settings on application startup.
/// Uses <see cref="ISettingsService.EnsureDefinitionAsync"/> for idempotent creation.
/// Order = 30 (runs after core settings infrastructure is seeded).
/// </summary>
public sealed class DefaultAuthSettingsSeeder : IDataSeeder
{
    private readonly ISettingsService _settingsService;
    private readonly ILogger<DefaultAuthSettingsSeeder> _logger;

    /// <inheritdoc />
    public int Order => 30;

    /// <summary>
    /// Initializes a new instance of <see cref="DefaultAuthSettingsSeeder"/>.
    /// </summary>
    /// <param name="settingsService">The settings service for idempotent definition creation.</param>
    /// <param name="logger">Logger for seeding progress.</param>
    public DefaultAuthSettingsSeeder(
        ISettingsService settingsService,
        ILogger<DefaultAuthSettingsSeeder> logger)
    {
        _settingsService = settingsService;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Seeding auth settings definitions...");

        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: "auth.application.default-domain",
            DataType: SettingDataType.String,
            DefaultValue: "",
            DisplayName: "Default Domain",
            Description: "The default domain for auth cookies. Empty = host-only cookie.",
            Category: "Application",
            GroupKey: "auth.application",
            GroupDisplayName: "Auth Application",
            AllowedLevelKeys: ["system"]),
            cancellationToken);

        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: "auth.keycloak.shared-realm-name",
            DataType: SettingDataType.String,
            DefaultValue: null,
            DisplayName: "Shared Realm Name",
            Description: "The Keycloak realm name used for shared (non-enterprise) authentication.",
            Category: "Keycloak",
            GroupKey: "auth.keycloak",
            GroupDisplayName: "Auth Keycloak",
            AllowedLevelKeys: ["system"]),
            cancellationToken);

        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: "auth.keycloak.public-base-url",
            DataType: SettingDataType.String,
            DefaultValue: "http://localhost:8080",
            DisplayName: "Keycloak Public Base URL",
            Description: "The public-facing base URL for Keycloak (used in browser redirects).",
            Category: "Keycloak",
            GroupKey: "auth.keycloak",
            GroupDisplayName: "Auth Keycloak",
            AllowedLevelKeys: ["system"]),
            cancellationToken);

        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: "auth.application.default-tenant-slug",
            DataType: SettingDataType.String,
            DefaultValue: "",
            DisplayName: "Default Tenant Slug",
            Description: "When set, new users with zero memberships auto-join this tenant on first login/sign-up. Leave empty to disable simple sign-up.",
            Category: "Application",
            GroupKey: "auth.application",
            GroupDisplayName: "Auth Application",
            AllowedLevelKeys: ["system"]),
            cancellationToken);

        // The default role for new members is Tenant.DefaultRoleId, set through the roles API (GU-95).
        // The former auth.application.default-role setting is no longer defined; existing rows are left alone.

        // Invitations (GU-68)
        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: InvitationSettingKeys.LifetimeHours,
            DataType: SettingDataType.Int,
            DefaultValue: InvitationSettingKeys.LifetimeHoursDefault.ToString(CultureInfo.InvariantCulture),
            DisplayName: "Invitation Lifetime (hours)",
            Description: "How long a new or resent invitation link stays valid. A single invitation can be given a shorter expiry.",
            Category: "Invitations",
            GroupKey: "auth.invitations",
            GroupDisplayName: "Members > Invitations",
            AllowedLevelKeys: ["system", "tenant"],
            MinValue: InvitationSettingKeys.LifetimeHoursMin.ToString(CultureInfo.InvariantCulture),
            MaxValue: InvitationSettingKeys.LifetimeHoursMax.ToString(CultureInfo.InvariantCulture)),
            cancellationToken);

        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: InvitationSettingKeys.AcceptUrl,
            DataType: SettingDataType.String,
            DefaultValue: "",
            DisplayName: "Invitation Accept URL",
            Description: "The client app's page that accepts invitations, for example https://app.example.com/invite/{token}. Must contain {token}; may contain {tenantSlug} for apps that serve organizations on subdomains. Invitations cannot be sent while this is empty.",
            Category: "Invitations",
            GroupKey: "auth.invitations",
            GroupDisplayName: "Members > Invitations",
            AllowedLevelKeys: ["system"]),
            cancellationToken);

        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: InvitationSettingKeys.RequireVerifiedEmail,
            DataType: SettingDataType.Bool,
            DefaultValue: "false",
            DisplayName: "Require Verified Email for Invitations",
            Description: "When true, accepting an invitation also requires the identity provider to have verified the email. By default the invitation link, which was sent to that address, counts as proof.",
            Category: "Invitations",
            GroupKey: "auth.invitations",
            GroupDisplayName: "Members > Invitations",
            AllowedLevelKeys: ["system"]),
            cancellationToken);

        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: "auth.application.signup-creates-org",
            DataType: SettingDataType.Bool,
            DefaultValue: "false",
            DisplayName: "Sign-Up Creates Organization",
            Description: "When true, the sign-up flow collects an organization name and creates a new organization. When false, sign-up joins the default tenant.",
            Category: "Application",
            GroupKey: "auth.application",
            GroupDisplayName: "Auth Application",
            AllowedLevelKeys: ["system"]),
            cancellationToken);

        // Session timeouts. System administrators set the System value; a tenant may only
        // shorten it (enforced by SessionPolicyWriteValidator and again at resolution time).
        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: SessionSettingKeys.TokenLifetimeMinutes,
            DataType: SettingDataType.Int,
            DefaultValue: SessionSettingKeys.TokenLifetimeDefault.ToString(CultureInfo.InvariantCulture),
            DisplayName: "Token Lifetime (minutes)",
            Description: "How long a sign-in token is valid. A user who makes no request for this long must sign in again. A tenant value cannot be longer than the System value.",
            Category: "Sessions",
            GroupKey: "auth.session",
            GroupDisplayName: "Security > Sessions",
            AllowedLevelKeys: ["system", "tenant"],
            MinValue: SessionSettingKeys.TokenLifetimeMin.ToString(CultureInfo.InvariantCulture),
            MaxValue: SessionSettingKeys.TokenLifetimeMax.ToString(CultureInfo.InvariantCulture)),
            cancellationToken);

        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: SessionSettingKeys.AbsoluteLifetimeMinutes,
            DataType: SettingDataType.Int,
            DefaultValue: SessionSettingKeys.AbsoluteLifetimeDefault.ToString(CultureInfo.InvariantCulture),
            DisplayName: "Absolute Session Lifetime (minutes)",
            Description: "The longest a session can last from the user's last real sign-in, however active they are. Must be at least the token lifetime. A tenant value cannot be longer than the System value.",
            Category: "Sessions",
            GroupKey: "auth.session",
            GroupDisplayName: "Security > Sessions",
            AllowedLevelKeys: ["system", "tenant"],
            MinValue: SessionSettingKeys.AbsoluteLifetimeMin.ToString(CultureInfo.InvariantCulture),
            MaxValue: SessionSettingKeys.AbsoluteLifetimeMax.ToString(CultureInfo.InvariantCulture)),
            cancellationToken);

        await SeedEnterpriseDefinitionsAsync(cancellationToken);

        _logger.LogInformation("Auth settings definitions seeded successfully");
    }

    /// <summary>The enterprise organization settings (GU-69), all at System level.</summary>
    private async Task SeedEnterpriseDefinitionsAsync(CancellationToken cancellationToken)
    {
        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: EnterpriseSettingKeys.PublicUrl,
            DataType: SettingDataType.String,
            DefaultValue: "",
            DisplayName: "Public URL",
            Description: "The shared host's address as people type it, for example https://example.com. An organization's own address adds its slug before the host (https://acme.example.com). Required for enterprise organizations; its host must be the default domain.",
            Category: "Application",
            GroupKey: "auth.application",
            GroupDisplayName: "Auth Application",
            AllowedLevelKeys: ["system"],
            RegexPattern: @"^$|^https?://[a-z0-9.-]+(:[0-9]{1,5})?/?$",
            ValidationMessage: "An address such as https://example.com: a scheme and a lower-case host, with no path."),
            cancellationToken);

        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: EnterpriseSettingKeys.Creation,
            DataType: SettingDataType.String,
            DefaultValue: EnterpriseSettingKeys.CreationSystemAdmins,
            DisplayName: "Who May Create Enterprise Organizations",
            Description: $"'{EnterpriseSettingKeys.CreationSystemAdmins}': System Admins only. '{EnterpriseSettingKeys.CreationVerifiedUsers}': anyone signed in whose email the identity provider verified (self-service). Each enterprise organization gets its own identity provider realm.",
            Category: "Enterprise",
            GroupKey: "auth.enterprise",
            GroupDisplayName: "Enterprise Organizations",
            AllowedLevelKeys: ["system"],
            RegexPattern: $"^({EnterpriseSettingKeys.CreationSystemAdmins}|{EnterpriseSettingKeys.CreationVerifiedUsers})$",
            ValidationMessage: $"'{EnterpriseSettingKeys.CreationSystemAdmins}' or '{EnterpriseSettingKeys.CreationVerifiedUsers}'."),
            cancellationToken);

        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: EnterpriseSettingKeys.MaxOrganizations,
            DataType: SettingDataType.Int,
            DefaultValue: EnterpriseSettingKeys.MaxOrganizationsDefault.ToString(CultureInfo.InvariantCulture),
            DisplayName: "Maximum Enterprise Organizations",
            Description: "The most enterprise organizations this deployment holds, counting those being created. Each has its own realm; a Keycloak cluster handles a few hundred.",
            Category: "Enterprise",
            GroupKey: "auth.enterprise",
            GroupDisplayName: "Enterprise Organizations",
            AllowedLevelKeys: ["system"],
            MinValue: "0"),
            cancellationToken);

        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: EnterpriseSettingKeys.MaxPerCreator,
            DataType: SettingDataType.Int,
            DefaultValue: EnterpriseSettingKeys.MaxPerCreatorDefault.ToString(CultureInfo.InvariantCulture),
            DisplayName: "Enterprise Organizations per Person",
            Description: "The most enterprise organizations one person who is not a System Admin may have created, so self-service cannot fill the deployment's limit.",
            Category: "Enterprise",
            GroupKey: "auth.enterprise",
            GroupDisplayName: "Enterprise Organizations",
            AllowedLevelKeys: ["system"],
            MinValue: "0"),
            cancellationToken);

        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: EnterpriseSettingKeys.PasswordMinLength,
            DataType: SettingDataType.Int,
            DefaultValue: EnterpriseSettingKeys.PasswordMinLengthDefault.ToString(CultureInfo.InvariantCulture),
            DisplayName: "Enterprise Realm Minimum Password Length",
            Description: "The shortest password enterprise realms accept. 15 follows NIST SP 800-63B for a password used alone; there are no composition rules. A change reaches existing realms and applies at each person's next password change.",
            Category: "Enterprise",
            GroupKey: "auth.enterprise",
            GroupDisplayName: "Enterprise Organizations",
            AllowedLevelKeys: ["system"],
            MinValue: EnterpriseSettingKeys.PasswordMinLengthMin.ToString(CultureInfo.InvariantCulture),
            MaxValue: EnterpriseSettingKeys.PasswordMinLengthMax.ToString(CultureInfo.InvariantCulture)),
            cancellationToken);

        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: EnterpriseSettingKeys.SmtpPassword,
            DataType: SettingDataType.String,
            DefaultValue: "",
            DisplayName: "Enterprise Realm SMTP Password",
            Description: "The SMTP password enterprise realms use when the shared realm's SMTP server needs one. Keycloak never returns the shared realm's password, so it is set here. Encrypted at rest.",
            Category: "Enterprise",
            GroupKey: "auth.enterprise",
            GroupDisplayName: "Enterprise Organizations",
            AllowedLevelKeys: ["system"],
            IsSecret: true,
            IsEncrypted: true),
            cancellationToken);

        // GU-143: the API's client keys, the keys it proves its identity to the identity provider with
        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: ClientKeySettingKeys.Provider,
            DataType: SettingDataType.String,
            DefaultValue: ClientKeySettingKeys.ProviderDefault,
            DisplayName: "Sign-in Key Provider",
            Description: $"Where new sign-in keys are kept. '{ClientKeySettingKeys.ProviderDefault}': encrypted in this database under the master key. A key service package (AWS KMS, Azure Key Vault, HashiCorp Vault) adds its own name. A change applies at the next rotation.",
            Category: "Security",
            GroupKey: "auth.client-keys",
            GroupDisplayName: "Sign-in Keys",
            AllowedLevelKeys: ["system"],
            RegexPattern: "^[a-z0-9-]{1,64}$",
            ValidationMessage: "A provider name: lower-case letters, digits and hyphens."),
            cancellationToken);

        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: ClientKeySettingKeys.Algorithm,
            DataType: SettingDataType.String,
            DefaultValue: ClientKeySettingKeys.AlgorithmDefault,
            DisplayName: "Sign-in Key Algorithm",
            Description: $"The signature algorithm of new sign-in keys: '{ClientKeyAlgorithms.ES256}' (ECDSA P-256) or '{ClientKeyAlgorithms.PS256}' (RSA-PSS, 3072 bits), both FIPS-approved. A change applies at the next rotation; the key in use keeps working until then.",
            Category: "Security",
            GroupKey: "auth.client-keys",
            GroupDisplayName: "Sign-in Keys",
            AllowedLevelKeys: ["system"],
            RegexPattern: $"^({ClientKeyAlgorithms.ES256}|{ClientKeyAlgorithms.PS256})$",
            ValidationMessage: $"'{ClientKeyAlgorithms.ES256}' or '{ClientKeyAlgorithms.PS256}'."),
            cancellationToken);

        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: ClientKeySettingKeys.RotationDays,
            DataType: SettingDataType.Int,
            DefaultValue: ClientKeySettingKeys.RotationDaysDefault.ToString(CultureInfo.InvariantCulture),
            DisplayName: "Sign-in Key Rotation (Days)",
            Description: "The age at which a sign-in key GroundUp generated is replaced automatically, with no sign-in interrupted. An imported key is never replaced automatically; GroundUp warns before its date.",
            Category: "Security",
            GroupKey: "auth.client-keys",
            GroupDisplayName: "Sign-in Keys",
            AllowedLevelKeys: ["system"],
            MinValue: ClientKeySettingKeys.RotationDaysMin.ToString(CultureInfo.InvariantCulture),
            MaxValue: ClientKeySettingKeys.RotationDaysMax.ToString(CultureInfo.InvariantCulture)),
            cancellationToken);

        await _settingsService.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key: ClientKeySettingKeys.WarningDays,
            DataType: SettingDataType.Int,
            DefaultValue: ClientKeySettingKeys.WarningDaysDefault.ToString(CultureInfo.InvariantCulture),
            DisplayName: "Sign-in Key Warning (Days)",
            Description: "How many days before its rotation date GroundUp starts warning about a key it cannot replace itself: an imported key, or the provisioning client's key (replaced by repairing the Keycloak clients with replaceProvisioningKey, POST /api/system/client-keys/repair).",
            Category: "Security",
            GroupKey: "auth.client-keys",
            GroupDisplayName: "Sign-in Keys",
            AllowedLevelKeys: ["system"],
            MinValue: ClientKeySettingKeys.WarningDaysMin.ToString(CultureInfo.InvariantCulture),
            MaxValue: ClientKeySettingKeys.WarningDaysMax.ToString(CultureInfo.InvariantCulture)),
            cancellationToken);
    }
}
