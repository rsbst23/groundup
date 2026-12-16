using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Permissions;

/// <summary>
/// One permission a module or an application declares (GU-118): its key, the texts people and
/// translators read, its access level, and the permissions it is not much use without.
/// <para>
/// The key is <c>{module}.{resource}.{operation}</c>, or <c>{module}.{operation}</c> when the module has
/// a single resource (<c>settings.read</c>). <see cref="Module"/>, <see cref="Resource"/> and
/// <see cref="Operation"/> are read from the key, so they are never written twice. The rules are in
/// <see cref="PermissionConvention"/>.
/// </para>
/// </summary>
/// <param name="Key">The unique key, for example <c>auth.members.read</c>.</param>
/// <param name="Name">A short label for lists and tooltips (at most 40 characters).</param>
/// <param name="Description">
/// What the permission allows, where it shows up in the app, what it does not include, and what it is
/// usually used with. Shown to people building a policy and read by tools.
/// </param>
/// <param name="TranslatorNote">
/// Context for a translator or an LLM: what each term means in the app, which names stay untranslated,
/// and what kind of text this is. Never shown to users and not stored in the database.
/// </param>
/// <param name="AccessLevel">The permission's single access level.</param>
/// <param name="Requires">
/// Keys this permission is not much use without. Advice only: the editor warns when a policy lacks one;
/// the permission check ignores it. Empty when none.
/// </param>
/// <param name="SystemOnly">
/// Whether only the system may hold it: hidden from a tenant's catalogue and never added to a tenant policy.
/// </param>
public sealed record PermissionDefinition(
    string Key,
    string Name,
    string Description,
    string TranslatorNote,
    PermissionAccessLevel AccessLevel,
    IReadOnlyList<string> Requires,
    bool SystemOnly = false)
{
    /// <summary>The first segment of the key (<c>auth</c>, <c>settings</c>).</summary>
    public string Module => Segments[0];

    /// <summary>
    /// The middle segment of a three-part key (<c>members</c> in <c>auth.members.read</c>); the module's
    /// name for a two-part key (<c>settings</c> in <c>settings.read</c>).
    /// </summary>
    public string Resource => Segments.Length >= 3 ? Segments[1] : Segments[0];

    /// <summary>The last segment of the key (<c>read</c>, <c>update</c>, <c>assign</c>).</summary>
    public string Operation => Segments[^1];

    private string[] Segments => Key.Split('.');
}
