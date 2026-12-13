using GroundUp.Api.Controllers;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;

namespace ProjectTracker.Api.Controllers.Settings;

/// <summary>
/// Admin CRUD controller for setting definitions. Demonstrates the settings admin
/// service pattern — consuming applications copy and customize this controller
/// with their own authorization and routing requirements.
/// </summary>
[Route("api/settings/definitions")]
public sealed class SettingDefinitionsController : BaseController
{
    private readonly ISettingsAdminService _adminService;

    /// <summary>
    /// Initializes a new instance of <see cref="SettingDefinitionsController"/>.
    /// </summary>
    /// <param name="adminService">The settings admin service.</param>
    public SettingDefinitionsController(ISettingsAdminService adminService)
    {
        _adminService = adminService;
    }

    /// <summary>
    /// A page of setting definitions with their levels and options (GU-91). Sort: key, name, group,
    /// dataType, displayOrder (default); filter: group, dataType; search: key and name.
    /// </summary>
    /// <param name="filterParams">Paging, sorting, filters and search.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of setting definitions, with the paging headers.</returns>
    [HttpGet]
    public async Task<ActionResult<OperationResult<PaginatedData<SettingDefinitionDto>>>> GetAll(
        [FromQuery] FilterParams filterParams, CancellationToken cancellationToken = default)
    {
        var result = await _adminService.ListDefinitionsAsync(filterParams, cancellationToken);
        if (result.Success && result.Data is not null)
        {
            AddPaginationHeaders(result.Data);
        }

        return ToActionResult(result);
    }

    /// <summary>
    /// Gets a single setting definition by its unique identifier.
    /// </summary>
    /// <param name="id">The unique identifier of the definition.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The setting definition.</returns>
    [HttpGet("{id}")]
    public async Task<ActionResult<OperationResult<SettingDefinitionDto>>> GetById(
        Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _adminService.GetDefinitionByIdAsync(id, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>
    /// Creates a new setting definition with its associated options and allowed levels.
    /// </summary>
    /// <param name="dto">The definition creation data.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created setting definition.</returns>
    [HttpPost]
    public async Task<ActionResult<OperationResult<SettingDefinitionDto>>> Create(
        [FromBody] CreateSettingDefinitionDto dto, CancellationToken cancellationToken = default)
    {
        var result = await _adminService.CreateDefinitionAsync(dto, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>
    /// Updates an existing setting definition, replacing its options and allowed levels.
    /// </summary>
    /// <param name="id">The unique identifier of the definition to update.</param>
    /// <param name="dto">The definition update data.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated setting definition.</returns>
    [HttpPut("{id}")]
    public async Task<ActionResult<OperationResult<SettingDefinitionDto>>> Update(
        Guid id, [FromBody] UpdateSettingDefinitionDto dto, CancellationToken cancellationToken = default)
    {
        var result = await _adminService.UpdateDefinitionAsync(id, dto, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>
    /// Deletes a setting definition. Cascades to associated options, values,
    /// and allowed level records.
    /// </summary>
    /// <param name="id">The unique identifier of the definition to delete.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>An operation result indicating success or failure.</returns>
    [HttpDelete("{id}")]
    public async Task<ActionResult<OperationResult>> Delete(
        Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _adminService.DeleteDefinitionAsync(id, cancellationToken);
        return ToActionResult(result);
    }

}
