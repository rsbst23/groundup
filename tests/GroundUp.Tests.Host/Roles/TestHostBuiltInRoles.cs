using GroundUp.Auth.Core.Roles;
using GroundUp.Core.Constants;
using GroundUp.Tests.Host.Teams;

namespace GroundUp.Tests.Host.Roles;

/// <summary>
/// The test host's built-in role (GU-113): a role an application defines in code, owned at System and
/// assignable at the host's team level. Registered like an application's roles (<c>AddBuiltInRoles</c>).
/// </summary>
public sealed class TestHostBuiltInRoles : IBuiltInRoleProvider
{
    /// <summary>The role's name.</summary>
    public const string TeamReaderName = "Test Team Reader";

    /// <inheritdoc />
    public IReadOnlyList<BuiltInRoleDefinition> GetDefinitions() =>
    [
        new BuiltInRoleDefinition(
            TeamReaderName,
            "Reads the settings that apply to a team. Exists only in the framework's test host.",
            TeamScopeHierarchy.Key,
            [SettingsPermissionKeys.Read])
    ];
}
