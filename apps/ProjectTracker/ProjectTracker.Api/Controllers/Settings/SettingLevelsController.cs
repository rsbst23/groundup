using GroundUp.Api.Controllers;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;

namespace ProjectTracker.Api.Controllers.Settings;

/// <summary>
/// Lists the levels settings can be set at. Levels are registered in code
/// (<c>AddGroundUpScopes</c>) and synced at startup, so there is nothing to create, change or delete here.
/// </summary>
[Route("api/settings/levels")]
public sealed class SettingLevelsController : BaseController
{
    private readonly ISettingsAdminService _adminService;

    /// <summary>
    /// Initializes a new instance of <see cref="SettingLevelsController"/>.
    /// </summary>
    /// <param name="adminService">The settings admin service.</param>
    public SettingLevelsController(ISettingsAdminService adminService)
    {
        _adminService = adminService;
    }

    /// <summary>
    /// Gets all levels ordered by display order.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A list of all levels.</returns>
    [HttpGet]
    public async Task<ActionResult<OperationResult<IReadOnlyList<ScopeLevelDto>>>> GetAll(
        CancellationToken cancellationToken = default)
    {
        var result = await _adminService.GetAllLevelsAsync(cancellationToken);
        return ToActionResult(result);
    }
}
