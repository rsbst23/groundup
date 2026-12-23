namespace GroundUp.Core.Security;

/// <summary>
/// The key of "this role, held at this scope" (GU-40, design E2). An effective grant row stores it, and the record
/// filter compares it with the keys of the roles the person holds at each scope, so one indexed column matches both.
/// A role held at the organization and counted at a project gives the project's key: grants are matched at the
/// scope of the record they protect.
/// </summary>
public static class AccessPairKey
{
    private static readonly Guid Namespace = new("4f0c6a52-8d1b-4e7a-9a3c-2b5e7d9f1c08");

    /// <summary>The key of <paramref name="roleId"/> held at <paramref name="scopeId"/>.</summary>
    public static Guid Of(Guid scopeId, Guid roleId)
    {
        Span<byte> name = stackalloc byte[32];
        scopeId.TryWriteBytes(name[..16], bigEndian: true, out _);
        roleId.TryWriteBytes(name[16..], bigEndian: true, out _);
        return NameBasedGuid.Create(Namespace, name);
    }
}
