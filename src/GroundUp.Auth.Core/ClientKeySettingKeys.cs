namespace GroundUp.Auth.Core;

/// <summary>
/// The System settings for the API's client keys (GU-143).
/// </summary>
public static class ClientKeySettingKeys
{
    /// <summary>The key provider for new keys.</summary>
    public const string Provider = "auth.client-keys.provider";

    /// <summary>The default provider: private keys encrypted in the database.</summary>
    public const string ProviderDefault = "database";

    /// <summary>The algorithm for new keys (<see cref="ClientKeyAlgorithms"/>); applied at the next rotation.</summary>
    public const string Algorithm = "auth.client-keys.algorithm";

    /// <summary>The default algorithm.</summary>
    public const string AlgorithmDefault = ClientKeyAlgorithms.ES256;

    /// <summary>The age in days at which a generated key is replaced.</summary>
    public const string RotationDays = "auth.client-keys.rotation-days";

    /// <summary>The default rotation age.</summary>
    public const int RotationDaysDefault = 90;

    /// <summary>The smallest rotation age.</summary>
    public const int RotationDaysMin = 7;

    /// <summary>The largest rotation age.</summary>
    public const int RotationDaysMax = 365;

    /// <summary>How many days before the rotation date of a key GroundUp cannot rotate itself it starts warning.</summary>
    public const string WarningDays = "auth.client-keys.warning-days";

    /// <summary>The default warning period.</summary>
    public const int WarningDaysDefault = 14;

    /// <summary>The shortest warning period.</summary>
    public const int WarningDaysMin = 1;

    /// <summary>The longest warning period.</summary>
    public const int WarningDaysMax = 90;
}
