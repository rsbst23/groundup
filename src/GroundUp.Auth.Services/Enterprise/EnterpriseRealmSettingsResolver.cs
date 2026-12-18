using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services.Session;
using GroundUp.Core.Abstractions;

namespace GroundUp.Auth.Services.Enterprise;

/// <summary>
/// What an enterprise organization's realm should have (GU-69, design §9a): SSO idle and access token lifespan =
/// the organization's resolved token lifetime (GroundUp's own "no request for this long" rule), SSO maximum = its
/// absolute session lifetime, and the password length setting. Used when the realm is created and when it is kept
/// in step.
/// </summary>
internal sealed class EnterpriseRealmSettingsResolver
{
    private readonly ISessionPolicyProvider _sessions;
    private readonly ISettingsService _settings;

    public EnterpriseRealmSettingsResolver(ISessionPolicyProvider sessions, ISettingsService settings)
    {
        _sessions = sessions;
        _settings = settings;
    }

    /// <summary>The settings for the realm of <paramref name="tenantId"/>.</summary>
    public async Task<EnterpriseRealmSettings> GetAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var policy = await _sessions.GetPolicyForTenantAsync(tenantId, cancellationToken);
        var tokenSeconds = (int)policy.TokenLifetime.TotalSeconds;

        var length = await _settings.GetAsync<int>(EnterpriseSettingKeys.PasswordMinLength, cancellationToken);
        var passwordLength = Math.Clamp(
            length is { Success: true } ? length.Data : EnterpriseSettingKeys.PasswordMinLengthDefault,
            EnterpriseSettingKeys.PasswordMinLengthMin, EnterpriseSettingKeys.PasswordMinLengthMax);

        return new EnterpriseRealmSettings(passwordLength,
            new RealmSessionSpec(tokenSeconds, (int)policy.AbsoluteLifetime.TotalSeconds, tokenSeconds));
    }
}
