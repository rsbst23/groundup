using GroundUp.Api.Controllers;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;

namespace GroundUp.Tests.Host.TestItems;

[Route("api/test-items")]
public class TestItemsController : BaseController
{
    private readonly TestItemService _service;

    public TestItemsController(TestItemService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ActionResult<OperationResult<PaginatedData<TestItemDto>>>> GetAll([FromQuery] FilterParams filterParams, CancellationToken ct = default)
    {
        var result = await _service.GetAllAsync(filterParams, ct);
        if (result.Success && result.Data is not null)
            AddPaginationHeaders(result.Data);
        return ToActionResult(result);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<OperationResult<TestItemDto>>> GetById(Guid id, CancellationToken ct = default)
        => ToActionResult(await _service.GetByIdAsync(id, ct));

    [HttpPost]
    public async Task<ActionResult<OperationResult<TestItemDto>>> Create([FromBody] TestItemDto dto, CancellationToken ct = default)
    {
        var result = await _service.AddAsync(dto, ct);
        if (result.Success && result.StatusCode == 201)
            return CreatedAtAction(nameof(GetById), new { id = result.Data!.Id }, result);
        return ToActionResult(result);
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<OperationResult<TestItemDto>>> Update(Guid id, [FromBody] TestItemDto dto, CancellationToken ct = default)
        => ToActionResult(await _service.UpdateAsync(id, dto, ct));

    [HttpDelete("{id}")]
    public async Task<ActionResult<OperationResult>> Delete(Guid id, CancellationToken ct = default)
        => ToActionResult(await _service.DeleteAsync(id, ct));
}