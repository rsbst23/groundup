namespace GroundUp.Auth.Core.Roles;

/// <summary>
/// How an application contributes roles it defines in code (GU-113), the way it contributes permissions
/// through <see cref="Permissions.IPermissionDefinitionProvider"/>. Register one with
/// <c>AddBuiltInRoles&lt;T&gt;()</c>; the seeder creates and updates the roles at startup.
/// </summary>
public interface IBuiltInRoleProvider
{
    /// <summary>The roles this application defines.</summary>
    IReadOnlyList<BuiltInRoleDefinition> GetDefinitions();
}
