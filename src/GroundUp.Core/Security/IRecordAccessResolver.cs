using GroundUp.Core.Scopes;

namespace GroundUp.Core.Security;

/// <summary>
/// What a person may do to secured records at some scopes (GU-40, D12): for one permission, per scope whether the
/// feature permission is held and the keys of the roles held there, and which policies allow or deny the permission.
/// The record filter matches these ids against the stored effective grants. The auth module implements it; the
/// secured repositories reach access only through it, so they never depend on the auth module.
/// </summary>
public interface IRecordAccessResolver
{
    /// <summary>
    /// Resolves <paramref name="permissionKey"/> at <paramref name="scopes"/> for <paramref name="userId"/>, or, when
    /// it is null, for the person of an <see cref="IRecordAccessScope.AsUser"/> block, else the current user.
    /// Fails closed: a scope whose data cannot be read is reported with the feature not held.
    /// </summary>
    Task<RecordAccess> ResolveAsync(
        string permissionKey,
        IReadOnlyCollection<ScopeRef> scopes,
        Guid? userId = null,
        CancellationToken cancellationToken = default);
}
