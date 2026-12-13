using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Models;
using GroundUp.Core.Results;

namespace GroundUp.Data.Abstractions;

/// <summary>
/// Data access for the settings runtime: setting levels, definitions and values, with the query shapes
/// the cascading resolution needs (lookups by key, scope chain walks, batch value reads).
/// </summary>
public interface ISettingsRepository
{
    /// <summary>
    /// Returns the id of the level with this key (for example "system"), or null.
    /// </summary>
    /// <param name="key">The level key; matched exactly (keys are lower case).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Guid?> GetLevelIdByKeyAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the key of the level with this id, or null.
    /// </summary>
    /// <param name="levelId">The level id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<string?> GetLevelKeyByIdAsync(Guid levelId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the definition with this key, including its allowed levels and options, or null.
    /// </summary>
    /// <param name="key">The definition key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<SettingDefinitionDto?> GetDefinitionByKeyAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns every definition, including allowed levels and options. Order is not defined.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<SettingDefinitionDto>> GetAllDefinitionsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the group with this key, or null.
    /// </summary>
    /// <param name="groupKey">The group key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<SettingGroupDto?> GetGroupByKeyAsync(string groupKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the definitions in a group, including allowed levels and options. Order is not defined.
    /// </summary>
    /// <param name="groupId">The group id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<SettingDefinitionDto>> GetDefinitionsByGroupAsync(Guid groupId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the stored values of the given definitions at the given (level, scope) entries, in one
    /// query (GU-91): a scope chain's values, or a page of scopes' values.
    /// </summary>
    /// <param name="definitionIds">The definition ids.</param>
    /// <param name="entries">The (level, scope) pairs to read.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<SettingValueDto>> GetValuesAsync(
        IReadOnlyCollection<Guid> definitionIds,
        IReadOnlyCollection<SettingScopeEntry> entries,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// A page of definitions (GU-91), with their levels and options. Sort: <c>key</c>, <c>name</c>,
    /// <c>group</c>, <c>dataType</c>, <c>displayOrder</c> (default); filter: <c>group</c> (group key),
    /// <c>dataType</c>; search: key and name.
    /// </summary>
    /// <param name="filter">Paging, sorting, filters and search.</param>
    /// <param name="visibleOnly">Leave out definitions with <c>IsVisible = false</c>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<PaginatedData<SettingDefinitionDto>> GetDefinitionsPageAsync(
        FilterParams filter, bool visibleOnly, CancellationToken cancellationToken = default);

    /// <summary>The scopes at a level that have a value for the definition (GU-91: "only overrides").</summary>
    /// <param name="definitionId">The definition id.</param>
    /// <param name="levelId">The level id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<Guid>> GetScopeIdsWithValuesAsync(
        Guid definitionId, Guid levelId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the stored value of a definition at one level and scope (GU-91: an empty write).
    /// </summary>
    /// <param name="definitionId">The definition id.</param>
    /// <param name="levelId">The level id.</param>
    /// <param name="scopeId">The scope id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The deleted value, or null when there was none.</returns>
    Task<SettingValueDto?> DeleteValueAsync(
        Guid definitionId, Guid levelId, Guid scopeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes every stored value at one scope, of any definition (GU-91: the scope was deleted).
    /// </summary>
    /// <param name="levelId">The scope's level id.</param>
    /// <param name="scopeId">The scope id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The keys of the definitions whose value was deleted.</returns>
    Task<IReadOnlyList<string>> DeleteValuesForScopeAsync(
        Guid levelId, Guid scopeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Inserts or updates the value of a definition at one level and scope. When a concurrent caller
    /// inserted the same value first (unique-constraint violation), the write is applied as an update.
    /// </summary>
    /// <param name="definitionId">The definition id.</param>
    /// <param name="levelId">The level id.</param>
    /// <param name="scopeId">The scope id; the System scope id for system-wide values.</param>
    /// <param name="value">The value to store (already encrypted when the setting is encrypted).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The saved value and the stored value it replaced.</returns>
    Task<SettingValueChangeDto> UpsertValueAsync(
        Guid definitionId, Guid levelId, Guid scopeId, string? value, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the stored value with this id and the key of its definition, or null.
    /// </summary>
    /// <param name="valueId">The value id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<SettingValueWithKeyDto?> FindValueAsync(Guid valueId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the stored value with this id.
    /// </summary>
    /// <param name="valueId">The value id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>False when the value does not exist (for example, deleted concurrently).</returns>
    Task<bool> DeleteValueByIdAsync(Guid valueId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the definition with the request's key, creating it when missing: the group (when missing),
    /// the definition and its allowed levels (matched by key, case-insensitive) in one transaction.
    /// An existing definition is returned unchanged. When a concurrent caller creates the same definition
    /// first (unique-constraint violation), the winner's definition is returned.
    /// </summary>
    /// <param name="request">The definition to ensure.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The definition; 500 when the creation failed and no definition exists afterwards.</returns>
    Task<OperationResult<SettingDefinitionDto>> EnsureDefinitionAsync(
        EnsureSettingDefinitionRequest request, CancellationToken cancellationToken = default);
}
