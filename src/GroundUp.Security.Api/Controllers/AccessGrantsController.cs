using GroundUp.Api.Controllers;
using GroundUp.Core.Results;
using GroundUp.Security;
using GroundUp.Security.Core.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace GroundUp.Security.Api.Controllers;

/// <summary>
/// Object-level grants over HTTP (GU-40). A thin adapter: who may read, grant, revoke and apply is decided by
/// <see cref="IAccessGrantService"/> at the item's scope.
/// </summary>
[Route("api/access-grants")]
public sealed class AccessGrantsController : BaseController
{
    private readonly IAccessGrantService _grants;

    /// <summary>Creates the controller.</summary>
    public AccessGrantsController(IAccessGrantService grants)
    {
        _grants = grants;
    }

    /// <summary>The grants that count for an item: its own and those inherited from above.</summary>
    [HttpGet]
    public async Task<ActionResult<OperationResult<IReadOnlyList<AccessGrantDto>>>> List(
        [FromQuery] string itemType, [FromQuery] Guid itemId, CancellationToken cancellationToken = default)
        => ToActionResult(await _grants.ListAsync(itemType, itemId, cancellationToken));

    /// <summary>Gives a role a policy on an item.</summary>
    [HttpPost]
    public async Task<ActionResult<OperationResult<AccessGrantDto>>> Grant(
        [FromBody] GrantAccessRequest request, CancellationToken cancellationToken = default)
        => ToActionResult(await _grants.GrantAsync(request, cancellationToken));

    /// <summary>Removes a grant.</summary>
    [HttpDelete("{id}")]
    public async Task<ActionResult<OperationResult>> Revoke(Guid id, CancellationToken cancellationToken = default)
        => ToActionResult(await _grants.RevokeAsync(id, cancellationToken));

    /// <summary>A scope's grant changes waiting to be applied.</summary>
    [HttpGet("pending")]
    public async Task<ActionResult<OperationResult<IReadOnlyList<PendingAccessChangeDto>>>> Pending(
        [FromQuery] string levelKey, [FromQuery] Guid scopeId, CancellationToken cancellationToken = default)
        => ToActionResult(await _grants.PendingAsync(levelKey, scopeId, cancellationToken));

    /// <summary>Applies a scope's waiting grant changes in the background (202).</summary>
    [HttpPost("apply")]
    public async Task<ActionResult<OperationResult>> Apply([FromBody] ApplyRequest request, CancellationToken cancellationToken = default)
        => ToActionResult(await _grants.ApplyAsync(request.LevelKey, request.ScopeId, cancellationToken));

    /// <summary>The scope whose waiting changes are applied.</summary>
    /// <param name="LevelKey">The scope's level (for example "project").</param>
    /// <param name="ScopeId">The scope.</param>
    public sealed record ApplyRequest(string LevelKey, Guid ScopeId);
}
