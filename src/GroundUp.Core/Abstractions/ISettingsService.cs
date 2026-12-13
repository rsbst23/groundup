using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Models;
using GroundUp.Core.Results;

namespace GroundUp.Core.Abstractions;

/// <summary>
/// Service interface for all settings operations — resolving effective values,
/// setting overrides, retrieving all settings for a scope, and deleting overrides.
/// The caller provides a scope chain (ordered from most specific to least specific)
/// and the service resolves the effective value using cascade resolution.
/// <para>
/// The list reads and <see cref="GetTypedValueAsync"/> are for callers acting for a user: they ask
/// <see cref="ISettingsAuthorizer.CanReadAsync"/> for the chain's most specific scope and refuse with
/// 403 PERMISSION_REQUIRED (GU-91; a "read below" right held above counts, which an attribute checked
/// at the request's scope could not express). <c>GetAsync&lt;T&gt;</c> is for application code reading its
/// own configuration and is not checked. Writes and deletes ask <see cref="ISettingsAuthorizer"/> too.
/// </para>
/// </summary>
public interface ISettingsService
{
    /// <summary>
    /// Resolves a single setting to a typed value by walking the scope chain
    /// from most specific to least specific, returning the first match or the default.
    /// </summary>
    /// <typeparam name="T">The CLR type to deserialize the setting value into.</typeparam>
    /// <param name="key">The setting definition key.</param>
    /// <param name="scopeChain">
    /// Ordered list of scope entries from most specific to least specific.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// An <see cref="OperationResult{T}"/> containing the typed value on success,
    /// or a failure result if the key is not found or the value cannot be converted.
    /// </returns>
    Task<OperationResult<T>> GetAsync<T>(
        string key,
        IReadOnlyList<SettingScopeEntry> scopeChain,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates or updates a setting value at a specific level and scope.
    /// Validates the value against the definition's rules before persisting.
    /// </summary>
    /// <param name="key">The setting definition key.</param>
    /// <param name="value">The serialized value to store.</param>
    /// <param name="levelId">The cascade level to set the value at.</param>
    /// <param name="scopeId">
    /// The specific entity at the level (e.g., TenantId). At the System level, null or
    /// <see cref="Scopes.ScopeIds.System"/> (null is stored as the System scope id). Every other
    /// level needs a scope: null there is 400.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// An <see cref="OperationResult{T}"/> containing the created or updated
    /// <see cref="SettingValueDto"/> on success, or a failure result if validation fails.
    /// </returns>
    Task<OperationResult<SettingValueDto>> SetAsync(
        string key,
        string value,
        Guid levelId,
        Guid? scopeId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves all settings with their effective values for the given scope chain.
    /// Secret values are masked in the response.
    /// </summary>
    /// <param name="scopeChain">
    /// Ordered list of scope entries from most specific to least specific.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// An <see cref="OperationResult{T}"/> containing a list of
    /// <see cref="ResolvedSettingDto"/> ordered by display order.
    /// </returns>
    Task<OperationResult<IReadOnlyList<ResolvedSettingDto>>> GetAllForScopeAsync(
        IReadOnlyList<SettingScopeEntry> scopeChain,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves all settings in a specific group with their effective values
    /// for the given scope chain. Secret values are masked in the response.
    /// </summary>
    /// <param name="groupKey">The setting group key.</param>
    /// <param name="scopeChain">
    /// Ordered list of scope entries from most specific to least specific.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// An <see cref="OperationResult{T}"/> containing a list of
    /// <see cref="ResolvedSettingDto"/> for the group, ordered by display order.
    /// </returns>
    Task<OperationResult<IReadOnlyList<ResolvedSettingDto>>> GetGroupAsync(
        string groupKey,
        IReadOnlyList<SettingScopeEntry> scopeChain,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a setting value override, causing the setting to revert to the
    /// next value in the cascade chain or the definition default.
    /// </summary>
    /// <param name="settingValueId">The unique identifier of the setting value to delete.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// An <see cref="OperationResult"/> indicating success or failure.
    /// Returns NotFound if the setting value does not exist.
    /// </returns>
    Task<OperationResult> DeleteValueAsync(
        Guid settingValueId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes every setting value stored at <paramref name="scope"/> (GU-91). An application calls it
    /// when it deletes a scope of its own level (next to the auth module's <c>OnScopeDeletedAsync</c>),
    /// so the scope leaves no values behind. Not checked: the caller was already allowed to delete the scope.
    /// </summary>
    /// <param name="scope">The deleted scope.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult> DeleteValuesForScopeAsync(Scopes.ScopeRef scope, CancellationToken cancellationToken = default);

    /// <summary>
    /// A page of the visible settings resolved for the current scope chain (GU-91, <c>GET /api/settings</c>).
    /// Sort: <c>key</c>, <c>name</c>, <c>group</c>, <c>displayOrder</c> (default); filter: <c>group</c>
    /// (group key); search: key and name. Checked like the other reads; secrets masked.
    /// </summary>
    /// <param name="filter">Paging, sorting, filters and search.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<PaginatedData<ResolvedSettingDto>>> ListAsync(FilterParams filter, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves a single setting to a typed value using the scope chain
    /// from <see cref="IScopeChainProvider"/>. Convenience overload that
    /// avoids the caller needing to build a scope chain manually.
    /// </summary>
    /// <typeparam name="T">The CLR type to deserialize the setting value into.</typeparam>
    /// <param name="key">The setting definition key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// An <see cref="OperationResult{T}"/> containing the typed value on success,
    /// or a failure result if the key is not found or the value cannot be converted.
    /// </returns>
    Task<OperationResult<T>> GetAsync<T>(
        string key,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves all settings with their effective values using the scope chain
    /// from <see cref="IScopeChainProvider"/>. Convenience overload that
    /// avoids the caller needing to build a scope chain manually.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// An <see cref="OperationResult{T}"/> containing a list of
    /// <see cref="ResolvedSettingDto"/> ordered by display order.
    /// </returns>
    Task<OperationResult<IReadOnlyList<ResolvedSettingDto>>> GetAllForScopeAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves all settings in a specific group with their effective values
    /// using the scope chain from <see cref="IScopeChainProvider"/>. Convenience
    /// overload that avoids the caller needing to build a scope chain manually.
    /// </summary>
    /// <param name="groupKey">The setting group key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// An <see cref="OperationResult{T}"/> containing a list of
    /// <see cref="ResolvedSettingDto"/> for the group, ordered by display order.
    /// </returns>
    Task<OperationResult<IReadOnlyList<ResolvedSettingDto>>> GetGroupAsync(
        string groupKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves a single setting to its correctly-typed value (int, bool, string, etc.)
    /// based on the definition's DataType. Uses the scope chain from
    /// <see cref="IScopeChainProvider"/>. Returns the value as <c>object</c> so the
    /// API can serialize it with the correct JSON type (number, boolean, string).
    /// </summary>
    /// <param name="key">The setting definition key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// An <see cref="OperationResult{T}"/> containing the typed value boxed as object. A secret
    /// setting's value is masked (<c>***REDACTED***</c>), as in the list reads.
    /// </returns>
    /// <remarks>
    /// This is the read behind <c>GET /api/settings/{key}</c>, so it is checked like the
    /// list reads. Internal code that runs without a user (login, the session policy, seeders, the
    /// setup wizard) reads through <see cref="GetAsync{T}(string, CancellationToken)"/>, which stays open
    /// and returns the real value.
    /// </remarks>
    Task<OperationResult<object?>> GetTypedValueAsync(
        string key,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Idempotently ensures a setting definition exists. If a definition with the
    /// same <see cref="EnsureSettingDefinitionRequest.Key"/> already exists, returns
    /// it unchanged. Otherwise creates the definition, its group (if needed), and
    /// level associations.
    /// </summary>
    /// <param name="request">The definition to ensure.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// An <see cref="OperationResult{T}"/> containing the existing or newly created
    /// <see cref="SettingDefinitionDto"/>.
    /// </returns>
    Task<OperationResult<SettingDefinitionDto>> EnsureDefinitionAsync(
        EnsureSettingDefinitionRequest request,
        CancellationToken cancellationToken = default);
}
