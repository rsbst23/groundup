using GroundUp.Api.Controllers;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace ProjectTracker.Api.Controllers;

public class ProjectsController : BaseController
{
    private readonly ProjectService _service;

    public ProjectsController(ProjectService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ActionResult<OperationResult<PaginatedData<ProjectDto>>>> GetAll(
        [FromQuery] FilterParams filterParams, CancellationToken ct = default)
    {
        var result = await _service.GetAllAsync(filterParams, ct);
        if (result.Success && result.Data is not null)
            AddPaginationHeaders(result.Data);
        return ToActionResult(result);
    }

    /// <summary>A free key for a project with this name in the current organization (GU-117).</summary>
    [HttpGet("key-suggestion")]
    public async Task<ActionResult<OperationResult<string>>> KeySuggestion(
        [FromQuery] string? name, CancellationToken ct = default)
        => ToActionResult(await _service.SuggestKeyAsync(name, ct));

    [HttpGet("{id}")]
    public async Task<ActionResult<OperationResult<ProjectDto>>> GetById(
        Guid id, CancellationToken ct = default)
    {
        var result = await _service.GetByIdAsync(id, ct);
        return ToActionResult(result);
    }

    [HttpPost]
    public async Task<ActionResult<OperationResult<ProjectDto>>> Create(
        [FromBody] ProjectDto dto, CancellationToken ct = default)
    {
        var result = await _service.AddAsync(dto, ct);
        if (result.Success && result.StatusCode == 201)
            return CreatedAtAction(nameof(GetById), new { id = result.Data!.Id }, result);
        return ToActionResult(result);
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<OperationResult<ProjectDto>>> Update(
        Guid id, [FromBody] ProjectDto dto, CancellationToken ct = default)
    {
        var result = await _service.UpdateAsync(id, dto, ct);
        return ToActionResult(result);
    }

    [HttpDelete("{id}")]
    public async Task<ActionResult<OperationResult>> Delete(
        Guid id, CancellationToken ct = default)
    {
        var result = await _service.DeleteAsync(id, ct);
        return ToActionResult(result);
    }
}
