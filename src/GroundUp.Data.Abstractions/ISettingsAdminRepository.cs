using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Models;
using GroundUp.Core.Results;

namespace GroundUp.Data.Abstractions;

/// <summary>
/// Data access for administering settings metadata: groups and definitions (with their options and
/// allowed levels), plus a read of the levels. Writes return 404 when the target does not exist and
/// 409 <c>CONFLICT</c> when a unique key (group key, definition key) is already taken.
/// </summary>
public interface ISettingsAdminRepository
{
    #region Levels

    /// <summary>Returns all levels ordered by display order.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<ScopeLevelDto>> GetAllLevelsAsync(CancellationToken cancellationToken = default);

    #endregion

    #region Groups

    /// <summary>Returns all groups ordered by display order.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<SettingGroupDto>> GetAllGroupsAsync(CancellationToken cancellationToken = default);

    /// <summary>A page of groups (GU-91). Sort: key, name, displayOrder (default); search: key and name.</summary>
    /// <param name="filter">Paging, sorting and search.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<PaginatedData<SettingGroupDto>> GetGroupsPageAsync(FilterParams filter, CancellationToken cancellationToken = default);

    /// <summary>True when a group with this exact key exists.</summary>
    /// <param name="key">The group key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<bool> GroupKeyExistsAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Creates a group.</summary>
    /// <param name="dto">The new group.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created group; 409 when the key is taken.</returns>
    Task<OperationResult<SettingGroupDto>> CreateGroupAsync(CreateSettingGroupDto dto, CancellationToken cancellationToken = default);

    /// <summary>Updates a group.</summary>
    /// <param name="id">The group id.</param>
    /// <param name="dto">The new values.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated group; 404 when missing; 409 when the key is taken.</returns>
    Task<OperationResult<SettingGroupDto>> UpdateGroupAsync(Guid id, UpdateSettingGroupDto dto, CancellationToken cancellationToken = default);

    /// <summary>Deletes a group. Its definitions are kept and no longer belong to a group (same save).</summary>
    /// <param name="id">The group id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ok; 404 when missing.</returns>
    Task<OperationResult> DeleteGroupAsync(Guid id, CancellationToken cancellationToken = default);

    #endregion

    #region Definitions

    /// <summary>Returns all definitions with allowed levels and options, ordered by display order.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<SettingDefinitionDto>> GetAllDefinitionsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// A page of definitions with their levels and options (GU-91). Sort: key, name, group, dataType,
    /// displayOrder (default); filter: group (its key), dataType; search: key and name.
    /// </summary>
    /// <param name="filter">Paging, sorting, filters and search.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<PaginatedData<SettingDefinitionDto>> GetDefinitionsPageAsync(FilterParams filter, CancellationToken cancellationToken = default);

    /// <summary>Returns the definition with this id (with allowed levels and options), or null.</summary>
    /// <param name="id">The definition id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<SettingDefinitionDto?> GetDefinitionByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>True when a definition with this exact key exists.</summary>
    /// <param name="key">The definition key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<bool> DefinitionKeyExistsAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Creates a definition with its options and allowed levels in one save.</summary>
    /// <param name="dto">The new definition.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created definition; 409 when the key is taken.</returns>
    Task<OperationResult<SettingDefinitionDto>> CreateDefinitionAsync(CreateSettingDefinitionDto dto, CancellationToken cancellationToken = default);

    /// <summary>Updates a definition, replacing all of its options and allowed levels, in one save.</summary>
    /// <param name="id">The definition id.</param>
    /// <param name="dto">The new values.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated definition; 404 when missing; 409 when the key is taken.</returns>
    Task<OperationResult<SettingDefinitionDto>> UpdateDefinitionAsync(Guid id, UpdateSettingDefinitionDto dto, CancellationToken cancellationToken = default);

    /// <summary>Deletes a definition (its options, level links and values go with it).</summary>
    /// <param name="id">The definition id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ok; 404 when missing.</returns>
    Task<OperationResult> DeleteDefinitionAsync(Guid id, CancellationToken cancellationToken = default);

    #endregion
}
