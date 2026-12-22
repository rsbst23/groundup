using GroundUp.Api.Controllers;
using GroundUp.Audit.Core;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Services;

namespace ProjectTracker.Api.Controllers;

/// <summary>
/// Issues over HTTP (GU-92, R3): a project's list and create under the project, one issue by its key
/// (<c>WEB-12</c>). The assignee choices are the framework's <c>GET /api/scopes/project/{projectId}/people</c>.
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

    /// <summary>The organization's issues assigned to the people in <c>assigneeId</c>, from the projects the caller may read (GU-92D).</summary>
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
