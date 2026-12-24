using GroundUp.Api.Controllers;
using GroundUp.Audit.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Services;

namespace ProjectTracker.Api.Controllers;

/// <summary>
/// Issues over HTTP (GU-92, R3): a project's list and create under the project, one issue by its key
/// (<c>WEB-12</c>). The assignee choices are <c>GET /api/projects/{projectId}/assignees?areaId=</c> (GU-40).
/// </summary>
[Route("api")]
public sealed class IssuesController : BaseController
{
    private readonly IssueService _service;

    public IssuesController(IssueService service)
    {
        _service = service;
    }

    [HttpGet("projects/{projectId:guid}/issues")]
    public async Task<ActionResult<OperationResult<PaginatedData<IssueDto>>>> List(
        Guid projectId, [FromQuery] FilterParams filterParams, CancellationToken ct = default)
    {
        var result = await _service.ListAsync(projectId, filterParams, ct);
        if (result.Success && result.Data is not null)
            AddPaginationHeaders(result.Data);
        return ToActionResult(result);
    }

    [HttpPost("projects/{projectId:guid}/issues")]
    public async Task<ActionResult<OperationResult<IssueDto>>> Create(
        Guid projectId, [FromBody] IssueDto dto, CancellationToken ct = default)
    {
        var result = await _service.CreateAsync(projectId, dto, ct);
        if (result.Success && result.StatusCode == 201)
            return CreatedAtAction(nameof(Get), new { key = result.Data!.Key }, result);
        return ToActionResult(result);
    }

    /// <summary>
    /// The people an issue of the project in <c>areaId</c> (or without an area) can be assigned to (GU-40): its members
    /// matching <c>searchTerm</c>, one page, without those who could not see the issue there.
    /// </summary>
    [HttpGet("projects/{projectId:guid}/assignees")]
    public async Task<ActionResult<OperationResult<IReadOnlyList<ScopePersonDto>>>> Assignees(
        Guid projectId, [FromQuery] Guid? areaId, [FromQuery] FilterParams filterParams, CancellationToken ct = default)
        => ToActionResult(await _service.AssignableAsync(projectId, areaId, filterParams, ct));

    /// <summary>
    /// The organization's issues assigned to the people in <c>assigneeId</c>, from the projects the caller may read (GU-92D).
    /// With no <c>assigneeId</c> at all and a <c>searchTerm</c> (<c>WEB-12</c>, <c>12</c> or title text) it searches every
    /// project the caller may read (GU-169, quick search).
    /// </summary>
    [HttpGet("issues")]
    public async Task<ActionResult<OperationResult<PaginatedData<IssueDto>>>> ListAcross(
        [FromQuery] FilterParams filterParams, CancellationToken ct = default)
    {
        var result = await _service.ListAcrossAsync(filterParams, ct);
        if (result.Success && result.Data is not null)
            AddPaginationHeaders(result.Data);
        return ToActionResult(result);
    }

    [HttpGet("issues/{key}")]
    public async Task<ActionResult<OperationResult<IssueDto>>> Get(
        string key, CancellationToken ct = default)
        => ToActionResult(await _service.GetAsync(key, ct));

    /// <summary>The issue's history (GU-39), oldest first; 404 as the issue for someone who may not read it.</summary>
    [HttpGet("issues/{key}/history")]
    public async Task<ActionResult<OperationResult<PaginatedData<AuditEntryDto>>>> History(
        string key, [FromQuery] FilterParams filterParams, CancellationToken ct = default)
    {
        var result = await _service.HistoryAsync(key, filterParams, ct);
        if (result.Success && result.Data is not null)
            AddPaginationHeaders(result.Data);
        return ToActionResult(result);
    }

    [HttpPut("issues/{key}")]
    public async Task<ActionResult<OperationResult<IssueDto>>> Update(
        string key, [FromBody] IssueDto dto, CancellationToken ct = default)
        => ToActionResult(await _service.UpdateAsync(key, dto, ct));

    [HttpDelete("issues/{key}")]
    public async Task<ActionResult<OperationResult>> Delete(
        string key, CancellationToken ct = default)
        => ToActionResult(await _service.DeleteAsync(key, ct));
}
