using GroundUp.Api.Controllers;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Services;

namespace ProjectTracker.Api.Controllers;

/// <summary>The caller's stars on projects (GU-122), in the current organization. Only ever the caller's own.</summary>
[Route("api/stars")]
public sealed class StarsController : BaseController
{
    private readonly ProjectStarService _service;

    public StarsController(ProjectStarService service)
    {
        _service = service;
    }

    /// <summary>The caller's starred projects they may read, oldest star first.</summary>
    [HttpGet("projects")]
    public async Task<ActionResult<OperationResult<IReadOnlyList<StarredProjectDto>>>> List(CancellationToken ct = default)
        => ToActionResult(await _service.ListAsync(ct));

    /// <summary>Stars the project; starring it again changes nothing.</summary>
    [HttpPut("projects/{projectId:guid}")]
    public async Task<ActionResult<OperationResult<StarredProjectDto>>> Star(Guid projectId, CancellationToken ct = default)
        => ToActionResult(await _service.StarAsync(projectId, ct));

    /// <summary>Removes the caller's star on the project; no star is not an error.</summary>
    [HttpDelete("projects/{projectId:guid}")]
    public async Task<ActionResult<OperationResult>> Unstar(Guid projectId, CancellationToken ct = default)
        => ToActionResult(await _service.UnstarAsync(projectId, ct));
}
