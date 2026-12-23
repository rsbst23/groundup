using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Core.Permissions;

namespace GroundUp.Tests.Host.Permissions;

/// <summary>
/// The test host's own permission (GU-118): the only System-only key anywhere. No framework key is
/// System-only (a key is added when something enforces it), so the integration tests of the System-only
/// mechanism (hidden from a tenant's catalogue, refused in a tenant's policy, allowed in a System policy)
/// use this one. It is registered like an application's permissions (<c>AddPermissionDefinitions</c>).
/// </summary>
public sealed class TestHostPermissions : IPermissionDefinitionProvider
{
    /// <summary>The System-only key.</summary>
    public const string SystemOnlyKey = "platform.licenses.update";

    /// <summary>The System-only keys, as a list for tests that loop over them.</summary>
    public static readonly IReadOnlyList<string> SystemOnlyKeys = [SystemOnlyKey];

    /// <summary>GU-40: the test host's secured documents.</summary>
    public const string DocumentsRead = "host.documents.read";
    public const string DocumentsCreate = "host.documents.create";
    public const string DocumentsUpdate = "host.documents.update";
    public const string DocumentsDelete = "host.documents.delete";

    /// <inheritdoc />
    public IReadOnlyList<PermissionDefinition> GetDefinitions() =>
    [
        new PermissionDefinition(
            SystemOnlyKey,
            "Update Licenses",
            "Lets the system operator change an installation's licenses. Only a System Admin may hold it, so it is never offered to an organization. Exists only in the test host, to exercise System-only keys.",
            "Label of a permission in the framework's test host. \"System Admin\" is a fixed role name and stays in English. Do not translate the permission key.",
            PermissionAccessLevel.Write,
            [],
            SystemOnly: true),
        Document(DocumentsRead, "Read Documents", "Lets someone see a team's documents, where object-level grants allow.", PermissionAccessLevel.Read),
        Document(DocumentsCreate, "Create Documents", "Lets someone add documents to a team, into folders where grants allow.", PermissionAccessLevel.Write),
        Document(DocumentsUpdate, "Update Documents", "Lets someone change a team's documents, where grants allow.", PermissionAccessLevel.Write),
        Document(DocumentsDelete, "Delete Documents", "Lets someone remove a team's documents, where grants allow.", PermissionAccessLevel.Write),
    ];

    private static PermissionDefinition Document(string key, string name, string description, PermissionAccessLevel level) =>
        new(key, name, description + " Exists only in the test host.", "Label of a permission in the framework's test host. Do not translate the permission key.", level, []);
}
