namespace GroundUp.Auth.Core.Permissions;

/// <summary>
/// How a module or an application contributes its permissions (GU-118). The framework's own keys
/// come from providers too. Every registered provider's definitions are merged into the
/// <see cref="PermissionCatalog"/>, seeded into the database, validated at startup and checked by the
/// convention tests.
/// </summary>
public interface IPermissionDefinitionProvider
{
    /// <summary>The permissions this module or application defines.</summary>
    IReadOnlyList<PermissionDefinition> GetDefinitions();
}
