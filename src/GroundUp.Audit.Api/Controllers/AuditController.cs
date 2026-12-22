using GroundUp.Api.Controllers;
using GroundUp.Audit.Core;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;

namespace GroundUp.Audit.Api.Controllers;

/// <summary>
/// The audit log over HTTP (GU-39): a page of entries with the pagination headers. A thin adapter: which entries the
/// caller sees (<c>audit.read</c>) is decided by <see cref="IAuditService"/>. A record's history is the app's, behind its
/// own read check (Project Tracker's <c>GET /api/issues/{key}/history</c>).
/// </summary>
[Route("api/audit")]
public sealed class AuditController : BaseController
{
    private readonly IAuditService _audit;

    /// <summary>Creates the controller.</summary>
    public AuditController(IAuditService audit)
    {
        _audit = audit;
    }

    /// <summary>A page of the log, newest first.</summary>
    [HttpGet]
    public async Task<ActionResult<OperationResult<PaginatedData<AuditEntryDto>>>> List(
        [FromQuery] FilterParams filterParams, CancellationToken cancellationToken = default)
    {
        var result = await _audit.ListAsync(filterParams, cancellationToken);
        if (result.Success && result.Data is not null)
            AddPaginationHeaders(result.Data);
        return ToActionResult(result);
    }
}
