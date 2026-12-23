using GroundUp.Api.Controllers;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;

namespace GroundUp.Tests.Host.Documents;

public class DocumentsController : BaseController
{
    private readonly DocumentService _service;

    public DocumentsController(DocumentService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ActionResult<OperationResult<PaginatedData<DocumentDto>>>> GetAll(
        [FromQuery] Guid? teamId, [FromQuery] FilterParams filterParams, CancellationToken ct = default)
        => ToActionResult(await _service.ListAsync(teamId, filterParams, ct));

    [HttpGet("{id}")]
    public async Task<ActionResult<OperationResult<DocumentDto>>> GetById(Guid id, CancellationToken ct = default)
        => ToActionResult(await _service.GetByIdAsync(id, ct));

    [HttpPost]
    public async Task<ActionResult<OperationResult<DocumentDto>>> Create([FromBody] DocumentDto dto, CancellationToken ct = default)
        => ToActionResult(await _service.AddAsync(dto, ct));

    [HttpPut("{id}")]
    public async Task<ActionResult<OperationResult<DocumentDto>>> Update(Guid id, [FromBody] DocumentDto dto, CancellationToken ct = default)
        => ToActionResult(await _service.UpdateAsync(id, dto, ct));

    [HttpDelete("{id}")]
    public async Task<ActionResult<OperationResult>> Delete(Guid id, CancellationToken ct = default)
        => ToActionResult(await _service.DeleteAsync(id, ct));

    /// <summary>The documents among <c>ids</c> the caller may act on with <c>permission</c> (a set-based check).</summary>
    [HttpPost("allowed")]
    public async Task<ActionResult<OperationResult<IReadOnlyList<Guid>>>> Allowed([FromBody] AllowedRequest request, CancellationToken ct = default)
        => ToActionResult(await _service.AllowedAsync(request.Permission, request.Ids, ct));

    public sealed record AllowedRequest(string Permission, List<Guid> Ids);
}
