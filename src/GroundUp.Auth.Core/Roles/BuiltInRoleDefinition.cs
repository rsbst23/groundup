namespace GroundUp.Auth.Core.Roles;

/// <summary>
/// A role an application defines in code and GroundUp keeps in the database (GU-113): its name, what it
/// is for, the level it can be assigned at, and the permissions it holds. The framework knows nothing
/// of what the role means; "Project Viewer" is data the application supplies.
/// <para>
/// The role is owned at System, so every organization and scope below sees it, read-only ("defined
/// above"). Its permissions are kept equal to <see cref="PermissionKeys"/> at every start, so a change in
/// code is a change in the database.
/// </para>
/// </summary>
/// <param name="Name">The role's name, unique among built-in roles. It is also the name of the role's policy.</param>
/// <param name="Description">What the role is for, shown on the role's page.</param>
/// <param name="AssignableLevelKey">The key of the level the role is assigned at (for example an application's project level).</param>
/// <param name="PermissionKeys">The permissions the role allows; each must be in the permission catalogue. At least one.</param>
public sealed record BuiltInRoleDefinition(
    string Name,
    string Description,
    string AssignableLevelKey,
    IReadOnlyList<string> PermissionKeys);
