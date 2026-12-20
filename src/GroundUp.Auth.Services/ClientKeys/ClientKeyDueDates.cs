using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Abstractions;

namespace GroundUp.Auth.Services.ClientKeys;

/// <summary>
/// When a key needs a person (GU-143 Requirement 5.6): generated Keycloak-client keys rotate themselves, but an
/// imported key and the provisioning client's key are replaced by a System Admin, who is warned from
/// <c>auth.client-keys.warning-days</c> before the key's date. Shared by the background warnings, the overview and the
/// health check, so all three flag the same keys.
/// </summary>
internal static class ClientKeyDueDates
{
    /// <summary>The warning period in days, from the setting (clamped to its limits), or its default.</summary>
    public static async Task<int> WarningDaysAsync(ISettingsService settings, CancellationToken cancellationToken)
    {
        var result = await settings.GetAsync<int>(ClientKeySettingKeys.WarningDays, cancellationToken);
        return Math.Clamp(
            result.Success && result.Data > 0 ? result.Data : ClientKeySettingKeys.WarningDaysDefault,
            ClientKeySettingKeys.WarningDaysMin, ClientKeySettingKeys.WarningDaysMax);
    }

    /// <summary>Whether GroundUp leaves replacing <paramref name="key"/> to a person.</summary>
    public static bool NeedsAPerson(StoredClientKeyDto key)
        => key.Purpose == ClientKeyPurpose.Provisioning || key.Origin == ClientKeyOrigin.Imported;

    /// <summary>Whether <paramref name="key"/> is Active, needs a person, and is within <paramref name="warningDays"/> of its date or past it.</summary>
    public static bool NeedsReplacement(StoredClientKeyDto key, DateTime now, int warningDays)
        => key.Status == ClientKeyStatus.Active && NeedsAPerson(key) && key.RotationDueAt - now <= TimeSpan.FromDays(warningDays);
}