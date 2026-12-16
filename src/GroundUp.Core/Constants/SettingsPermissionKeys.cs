namespace GroundUp.Core.Constants;

/// <summary>
/// The permission keys that guard settings (GU-118), in one place for every project that checks them:
/// the settings services and the settings authorizer, which cannot reference each other's projects.
/// One key per operation, never implied: <see cref="Update"/> does not allow <see cref="Read"/>.
/// The definitions (names, descriptions, access levels) are in the auth module.
/// </summary>
public static class SettingsPermissionKeys
{
    /// <summary>Read setting values at the scope the caller is in.</summary>
    public const string Read = "settings.read";

    /// <summary>Set a setting value at the scope the caller is in.</summary>
    public const string Update = "settings.update";

    /// <summary>Clear a setting value at the scope the caller is in, so the scope inherits again.</summary>
    public const string Delete = "settings.delete";

    /// <summary>Read setting values in every scope below the one where this is held.</summary>
    public const string BelowRead = "settings.below.read";

    /// <summary>Set setting values in every scope below the one where this is held.</summary>
    public const string BelowUpdate = "settings.below.update";

    /// <summary>Clear setting values in every scope below the one where this is held.</summary>
    public const string BelowDelete = "settings.below.delete";
}
