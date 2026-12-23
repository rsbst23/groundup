using GroundUp.Api.Controllers;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Services;

namespace ProjectTracker.Api.Controllers;

/// <summary>
/// A project's areas over HTTP (GU-40). Their grants are the framework's <c>/api/access-grants?itemType=Area&amp;itemId=</c>.
/// </summary>
[Route("api/projects/{projectId:guid}/areas")]
public sealed class AreasController : BaseController
{
    private readonly AreaService _service;

    public AreasController(AreaService service)
    {
        _service = service;
    }

    /// <summary>The project's areas, parents before their children.</summary>
    [HttpGet]
    public async Task<ActionResult<OperationResult<IReadOnlyList<AreaDto>>>> List(Guid projectId, CancellationToken ct = default)
        => ToActionResult(await _service.ListAsync(projectId, ct));

    /// <summary>Creates an area, at the top or inside <c>parentId</c>.</summary>
    [HttpPost]
    public async Task<ActionResult<OperationResult<AreaDto>>> Create(Guid projectId, [FromBody] AreaDto dto, CancellationToken ct = default)
        => ToActionResult(await _service.CreateAsync(projectId, dto, ct));

    /// <summary>Renames, reorders or moves an area.</summary>
    [HttpPut("{areaId:guid}")]
    public async Task<ActionResult<OperationResult<AreaDto>>> Update(Guid projectId, Guid areaId, [FromBody] AreaDto dto, CancellationToken ct = default)
        => ToActionResult(await _service.UpdateAsync(projectId, areaId, dto, ct));

    /// <summary>Deletes an empty area.</summary>
    [HttpDelete("{areaId:guid}")]
    public async Task<ActionResult<OperationResult>> Delete(Guid projectId, Guid areaId, CancellationToken ct = default)
        => ToActionResult(await _service.DeleteAsync(projectId, areaId, ct));
}
