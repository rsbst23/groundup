using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Constants;

namespace GroundUp.Auth.Core.Permissions;

/// <summary>
/// The 6 permissions that guard settings (GU-118): read, update and delete at the scope the caller is in,
/// and the same three for the scopes below. They sit in the auth module because the settings authorizer
/// does; the key strings are in <see cref="SettingsPermissionKeys"/>, which the settings services share.
/// One key per operation and nothing implied: setting a value does not allow reading it.
/// </summary>
public sealed class SettingsPermissionDefinitions : IPermissionDefinitionProvider
{
    private const string ListNote = "A permission's name and description, shown in lists and tooltips while someone builds a policy. ";
    private const string SettingTerm = "A \"setting\" is a configuration value that an administrator can change (not a personal preference). ";
    private const string ScopeTerm = "\"Scope\" is a place where a value applies: the whole system, an organization, or a part inside an organization; a scope inherits a value from the scope above it until it sets its own. ";
    private const string BelowTerm = "\"Below\" means inside: the scopes that are parts of the scope where the permission is held. ";
    private const string KeyTerm = "Do not translate the permission key (for example settings.read).";

    private static readonly IReadOnlyList<PermissionDefinition> Definitions =
    [
        D(SettingsPermissionKeys.Read, "Read Settings", PermissionAccessLevel.Read,
            "Lets someone see settings and their values at the scope they are in: the value set here, the value inherited from above and where it comes from. Secret values stay masked. Opens the Settings page. Does not allow setting or clearing values, or reading settings in the scopes below (Read Settings Below).",
            ListNote + SettingTerm + ScopeTerm + KeyTerm),
        D(SettingsPermissionKeys.Update, "Update Settings", PermissionAccessLevel.Write,
            "Lets someone set a setting's value at the scope they are in, from a setting's page under Settings. Values at a scope above the one they are working in stay read-only. Does not allow reading values (Read Settings), clearing a value (Clear Settings) or changing settings in the scopes below (Update Settings Below). Usually held with Read Settings.",
            ListNote + SettingTerm + ScopeTerm + "\"Update\" sets or changes a value. " + KeyTerm,
            SettingsPermissionKeys.Read),
        D(SettingsPermissionKeys.Delete, "Clear Settings", PermissionAccessLevel.Write,
            "Lets someone clear a value set at the scope they are in, so the scope inherits the value from above again, or the default. Does not allow setting values (Update Settings), reading them (Read Settings) or clearing them in the scopes below (Clear Settings Below). Usually held with Read Settings.",
            ListNote + SettingTerm + ScopeTerm + "\"Clear\" removes the value set at this scope; it does not change the value above. The button of the same name is on a setting's page. " + KeyTerm,
            SettingsPermissionKeys.Read),
        D(SettingsPermissionKeys.BelowRead, "Read Settings Below", PermissionAccessLevel.Read,
            "Lets someone read settings in every scope below the one where it is held, and see those scopes in the settings tree. Does not count at the scope itself, which needs Read Settings. Does not allow changing or clearing values.",
            ListNote + SettingTerm + ScopeTerm + BelowTerm + KeyTerm),
        D(SettingsPermissionKeys.BelowUpdate, "Update Settings Below", PermissionAccessLevel.Write,
            "Lets someone set setting values in every scope below the one where it is held. Does not count at the scope itself (Update Settings), and does not allow reading values (Read Settings Below) or clearing them (Clear Settings Below). Usually held with Read Settings Below.",
            ListNote + SettingTerm + ScopeTerm + BelowTerm + "\"Update\" sets or changes a value. " + KeyTerm,
            SettingsPermissionKeys.BelowRead),
        D(SettingsPermissionKeys.BelowDelete, "Clear Settings Below", PermissionAccessLevel.Write,
            "Lets someone clear setting values in every scope below the one where it is held, so those scopes inherit again. Does not count at the scope itself (Clear Settings), and does not allow reading values (Read Settings Below) or setting them (Update Settings Below). Usually held with Read Settings Below.",
            ListNote + SettingTerm + ScopeTerm + BelowTerm + "\"Clear\" removes a value set at a scope so the scope inherits again. " + KeyTerm,
            SettingsPermissionKeys.BelowRead)
    ];

    /// <inheritdoc />
    public IReadOnlyList<PermissionDefinition> GetDefinitions() => Definitions;

    private static PermissionDefinition D(
        string key, string name, PermissionAccessLevel level, string description, string translatorNote, params string[] requires)
        => new(key, name, description, translatorNote, level, requires);
}
