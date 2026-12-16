using GroundUp.Core.Enums;

namespace GroundUp.Core.Abstractions;

/// <summary>
/// Decides whether the current caller may read, write or delete setting values at a given level and
/// scope. These rules depend on the call's arguments, so they cannot be expressed with
/// <c>[RequiresPermission]</c>, which decides from the method name alone.
/// <para>
/// <see cref="ISettingsService"/> calls this before changing anything. The default
/// implementation allows everything, so applications without the auth module keep working.
/// The auth module registers an implementation that enforces roles and permissions.
/// A future module (for example object-level security) can replace it.
/// </para>
/// </summary>
public interface ISettingsAuthorizer
{
    /// <summary>
    /// Checks whether the caller may write a value for <paramref name="key"/>.
    /// </summary>
    /// <param name="key">The setting key.</param>
    /// <param name="levelId">The level the value is written at.</param>
    /// <param name="levelKey">The key of that level (for example "system" or "tenant"); null for an unknown level.</param>
    /// <param name="scopeId">The scope the value applies to (tenant ID, user ID, or <see cref="Scopes.ScopeIds.System"/>).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Whether the write is allowed.</returns>
    Task<SettingsAuthorizationResult> AuthorizeWriteAsync(
        string key,
        Guid levelId,
        string? levelKey,
        Guid scopeId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether the caller may delete the stored value for <paramref name="key"/>.
    /// </summary>
    /// <param name="key">The setting key.</param>
    /// <param name="levelId">The level of the stored value.</param>
    /// <param name="levelKey">The key of that level; null for an unknown level.</param>
    /// <param name="scopeId">The scope of the stored value.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Whether the delete is allowed.</returns>
    Task<SettingsAuthorizationResult> AuthorizeDeleteAsync(
        string key,
        Guid levelId,
        string? levelKey,
        Guid scopeId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the caller may read settings at <paramref name="scope"/> (GU-91): read rights held
    /// there, or the "read below" right held above it.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<bool> CanReadAsync(Scopes.ScopeRef scope, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the caller may set a value at <paramref name="scope"/> (GU-91, GU-118), with the same rules
    /// as <see cref="AuthorizeWriteAsync"/> (including "not above the request's scope") but without
    /// logging a refusal: for flags such as "can edit" on a page.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<bool> CanUpdateAsync(Scopes.ScopeRef scope, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the caller may clear a value at <paramref name="scope"/> (GU-118), with the same rules
    /// as <see cref="AuthorizeDeleteAsync"/> but without logging a refusal: for the "can clear" flag on a page.
    /// Setting a value and clearing it are separate rights.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<bool> CanDeleteAsync(Scopes.ScopeRef scope, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the caller sees every child of <paramref name="parent"/> in the settings tree (GU-91),
    /// not only the ones they are a member of.
    /// </summary>
    /// <param name="parent">The parent scope.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<bool> SeesAllChildrenAsync(Scopes.ScopeRef parent, CancellationToken cancellationToken = default);
}
