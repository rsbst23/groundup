using GroundUp.Api.Controllers;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;

namespace ProjectTracker.Api.Controllers.Settings;

/// <summary>
/// Admin CRUD controller for setting groups. Demonstrates the settings admin
/// service pattern — consuming applications copy and customize this controller
/// with their own authorization and routing requirements.
/// </summary>
[Route("api/settings/groups")]
public sealed class SettingGroupsController : BaseController
{
    private readonly ISettingsAdminService _adminService;

    /// <summary>
    /// Initializes a new instance of <see cref="SettingGroupsController"/>.
    /// </summary>
    /// <param name="adminService">The settings admin service.</param>
    public SettingGroupsController(ISettingsAdminService adminService)
    {
        _adminService = adminService;
    }

    /// <summary>
    /// A page of setting groups (GU-91). Sort: key, name, displayOrder (default); search: key and name.
    /// </summary>
    /// <param name="filterParams">Paging, sorting and search.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of setting groups, with the paging headers.</returns>
    [HttpGet]
    public async Task<ActionResult<OperationResult<PaginatedData<SettingGroupDto>>>> GetAll(
        [FromQuery] FilterParams filterParams, CancellationToken cancellationToken = default)
    {
        var result = await _adminService.ListGroupsAsync(filterParams, cancellationToken);
        if (result.Success && result.Data is not null)
        {
            AddPaginationHeaders(result.Data);
        }

        return ToActionResult(result);
    }

    /// <summary>
    /// Creates a new setting group.
    /// </summary>
    /// <param name="dto">The group creation data.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created setting group.</returns>
    [HttpPost]
    public async Task<ActionResult<OperationResult<SettingGroupDto>>> Create(
        [FromBody] CreateSettingGroupDto dto, CancellationToken cancellationToken = default)
    {
        var result = await _adminService.CreateGroupAsync(dto, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>
    /// Updates an existing setting group.
    /// </summary>
    /// <param name="id">The unique identifier of the group to update.</param>
    /// <param name="dto">The group update data.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated setting group.</returns>
    [HttpPut("{id}")]
    public async Task<ActionResult<OperationResult<SettingGroupDto>>> Update(
        Guid id, [FromBody] UpdateSettingGroupDto dto, CancellationToken cancellationToken = default)
    {
        var result = await _adminService.UpdateGroupAsync(id, dto, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>
    /// Deletes a setting group. Definitions in the group are orphaned rather than deleted.
    /// </summary>
    /// <param name="id">The unique identifier of the group to delete.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>An operation result indicating success or failure.</returns>
    [HttpDelete("{id}")]
    public async Task<ActionResult<OperationResult>> Delete(
        Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _adminService.DeleteGroupAsync(id, cancellationToken);
        return ToActionResult(result);
    }

}
