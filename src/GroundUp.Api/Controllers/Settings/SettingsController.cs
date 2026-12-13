using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;

namespace GroundUp.Api.Controllers.Settings;

/// <summary>
/// Consumer-facing controller for resolving effective settings and setting overrides.
/// Uses <see cref="ISettingsService"/> convenience overloads that resolve the scope chain
/// from <see cref="IScopeChainProvider"/> automatically.
/// </summary>
[Route("api/settings")]
public sealed class SettingsController : BaseController
{
    private readonly ISettingsService _settingsService;
    private readonly ISettingsTreeService _treeService;

    /// <summary>
    /// Initializes a new instance of <see cref="SettingsController"/>.
    /// </summary>
    /// <param name="settingsService">The settings resolution service.</param>
    /// <param name="treeService">A setting over the scope tree (GU-91).</param>
    public SettingsController(ISettingsService settingsService, ISettingsTreeService treeService)
    {
        _settingsService = settingsService;
        _treeService = treeService;
    }

    /// <summary>
    /// Resolves the effective value for a single setting using the current scope chain.
    /// Returns the value in its correct type (int, bool, string, etc.) based on the
    /// setting definition's DataType.
    /// </summary>
    /// <param name="key">The setting definition key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The effective value in its correct type.</returns>
    [HttpGet("{key}")]
    public async Task<ActionResult<OperationResult<object?>>> GetByKey(
        string key, CancellationToken cancellationToken = default)
    {
        var result = await _settingsService.GetTypedValueAsync(key, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>
    /// A page of the visible settings with their effective values for the current scope (GU-91).
    /// Sort: key, name, group, displayOrder (default); filter: group (its key); search: key and name.
    /// Paging headers: X-Total-Count, X-Page-Number, X-Page-Size, X-Total-Pages.
    /// </summary>
    /// <param name="filterParams">Paging, sorting, filters and search.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of resolved settings.</returns>
    [HttpGet]
    public async Task<ActionResult<OperationResult<PaginatedData<ResolvedSettingDto>>>> GetAll(
        [FromQuery] FilterParams filterParams, CancellationToken cancellationToken = default)
    {
        var result = await _settingsService.ListAsync(filterParams, cancellationToken);
        if (result.Success && result.Data is not null)
        {
            AddPaginationHeaders(result.Data);
        }

        return ToActionResult(result);
    }

    /// <summary>
    /// A setting along the current scope's chain, System first (GU-91): the value set at each scope,
    /// the effective value and its source, and whether the caller may change it (only at the current scope).
    /// </summary>
    /// <param name="key">The setting key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet("{key}/values")]
    public async Task<ActionResult<OperationResult<SettingChainDto>>> GetValues(
        string key, CancellationToken cancellationToken = default)
        => ToActionResult(await _treeService.GetChainAsync(key, cancellationToken));

    /// <summary>
    /// A page of the children of a scope at or below the current scope, at one level, with the setting's
    /// value for each (GU-91). Search matches the name; overridesOnly keeps the children with their own value.
    /// </summary>
    /// <param name="key">The setting key.</param>
    /// <param name="parentLevel">The parent's level key.</param>
    /// <param name="parentScopeId">The parent's id.</param>
    /// <param name="level">The children's level key.</param>
    /// <param name="filterParams">Paging and search.</param>
    /// <param name="overridesOnly">Only children with their own value.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet("{key}/values/children")]
    public async Task<ActionResult<OperationResult<PaginatedData<SettingNodeDto>>>> GetChildValues(
        string key,
        [FromQuery] string parentLevel,
        [FromQuery] Guid parentScopeId,
        [FromQuery] string level,
        [FromQuery] FilterParams filterParams,
        [FromQuery] bool overridesOnly = false,
        CancellationToken cancellationToken = default)
    {
        var result = await _treeService.GetChildrenAsync(key, parentLevel, parentScopeId, level, filterParams, overridesOnly, cancellationToken);
        if (result.Success && result.Data is not null)
        {
            AddPaginationHeaders(result.Data);
        }

        return ToActionResult(result);
    }

    /// <summary>
    /// Resolves all settings in a specific group with their effective values
    /// for the current scope chain.
    /// </summary>
    /// <param name="groupKey">The setting group key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A list of resolved settings for the group.</returns>
    [HttpGet("groups/{groupKey}")]
    public async Task<ActionResult<OperationResult<IReadOnlyList<ResolvedSettingDto>>>> GetGroup(
        string groupKey, CancellationToken cancellationToken = default)
    {
        var result = await _settingsService.GetGroupAsync(groupKey, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>
    /// Sets a value at a specific level and scope for the given setting key.
    /// </summary>
    /// <param name="key">The setting definition key.</param>
    /// <param name="dto">The value, level, and scope to set.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created or updated setting value.</returns>
    [HttpPut("{key}")]
    public async Task<ActionResult<OperationResult<SettingValueDto>>> SetValue(
        string key, [FromBody] SetSettingValueDto dto, CancellationToken cancellationToken = default)
    {
        var result = await _settingsService.SetAsync(key, dto.Value, dto.LevelId, dto.ScopeId, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>
    /// Deletes a setting value override, causing the setting to revert to the
    /// next value in the cascade chain or the definition default.
    /// </summary>
    /// <param name="id">The unique identifier of the setting value to delete.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>An operation result indicating success or failure.</returns>
    [HttpDelete("values/{id}")]
    public async Task<ActionResult<OperationResult>> DeleteValue(
        Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _settingsService.DeleteValueAsync(id, cancellationToken);
        return ToActionResult(result);
    }

}
