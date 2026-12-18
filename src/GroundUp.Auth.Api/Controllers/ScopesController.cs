using GroundUp.Api.Controllers;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services.Scopes;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;

namespace GroundUp.Auth.Api.Controllers;

/// <summary>
/// The scope levels and the scopes under a scope, for pickers and admin screens (GU-105 design �8.1).
/// A thin HTTP adapter over <see cref="IScopeDirectoryService"/>, which limits what a caller sees to
/// their reach.
/// </summary>
[Route("api/scopes")]
public sealed class ScopesController : BaseController
{
    private readonly IScopeDirectoryService _directory;
    private readonly IScopeAccessService _access;
    private readonly IScopePeopleService _people;

    /// <summary>
    /// Initializes a new instance of <see cref="ScopesController"/>.
    /// </summary>
    public ScopesController(IScopeDirectoryService directory, IScopeAccessService access, IScopePeopleService people)
    {
        _directory = directory;
        _access = access;
        _people = people;
    }

    /// <summary>The registered levels (key, name, parent, inherit and nesting flags), in display order.</summary>
    [HttpGet("levels")]
    public async Task<ActionResult<OperationResult<IReadOnlyList<ScopeLevelDto>>>> Levels(CancellationToken cancellationToken = default)
        => ToActionResult(await _directory.ListLevelsAsync(cancellationToken));

    /// <summary>
    /// The scope picker's tree as far as it is known without loading branches (GU-105 task 13): the
    /// scopes the caller is a member of and the current scope, with the scopes above them; a System
    /// Admin gets System. Each node has its parent and <c>canEnter</c> (false for a scope shown only
    /// because it leads to one the caller may enter). Branches load with the children endpoint.
    /// </summary>
    [HttpGet("tree")]
    public async Task<ActionResult<OperationResult<IReadOnlyList<ScopeTreeNodeDto>>>> Tree(CancellationToken cancellationToken = default)
        => ToActionResult(await _directory.GetTreeAsync(cancellationToken));

    /// <summary>
    /// Scopes at any level whose name contains <c>q</c> (at least 2 characters) and that the caller may
    /// enter, at most 20, with the scopes above them, in the same shape as the tree.
    /// </summary>
    [HttpGet("tree/search")]
    public async Task<ActionResult<OperationResult<IReadOnlyList<ScopeTreeNodeDto>>>> SearchTree(
        [FromQuery] string? q = null, CancellationToken cancellationToken = default)
        => ToActionResult(await _directory.SearchAsync(q, cancellationToken));

    /// <summary>
    /// The scope an address names (GU-117): <c>?tenant={slug}</c> (left out on an organization's own
    /// host), optionally <c>&amp;level={levelKey}&amp;key={key}</c> for a scope directly under it, or
    /// <c>?level=system</c> for System. Answers the scope and its chain; 404, with no detail, when it
    /// does not exist or the caller may not enter it. The <c>X-GroundUp-Scope</c> header is ignored here.
    /// </summary>
    [HttpGet("resolve")]
    public async Task<ActionResult<OperationResult<ResolvedScopeDto>>> Resolve(
        [FromQuery] string? tenant = null,
        [FromQuery] string? level = null,
        [FromQuery] string? key = null,
        CancellationToken cancellationToken = default)
        => ToActionResult(await _directory.ResolveAsync(tenant, level, key, cancellationToken));

    /// <summary>
    /// The scopes of one level directly under a scope, paged (<c>FilterParams</c>: page and
    /// <c>searchTerm</c> on the name). <c>?level=</c> names the children's level; it may be left out when
    /// only one level sits under the parent's. Everything for someone who may manage below the parent,
    /// else the children the caller is a member of. Pagination metadata is also returned in the
    /// X-Total-Count, X-Page-Number, X-Page-Size and X-Total-Pages headers.
    /// </summary>
    [HttpGet("{levelKey}/{scopeId:guid}/children")]
    public async Task<ActionResult<OperationResult<PaginatedData<ScopeItemDto>>>> Children(
        string levelKey,
        Guid scopeId,
        [FromQuery] FilterParams filterParams,
        [FromQuery] string? level = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _directory.ListChildrenAsync(levelKey, scopeId, level, filterParams, cancellationToken: cancellationToken);
        if (result.Success && result.Data is not null)
        {
            AddPaginationHeaders(result.Data);
        }

        return ToActionResult(result);
    }

    /// <summary>
    /// The people of a scope (GU-92): its Active explicit members as id and name, never email, for anyone
    /// who may enter the scope (for pickers such as assign to). Searched by name, paged. 404 <c>SCOPE_NOT_FOUND</c> otherwise.
    /// </summary>
    [HttpGet("{levelKey}/{scopeId:guid}/people")]
    public async Task<ActionResult<OperationResult<PaginatedData<ScopePersonDto>>>> People(
        string levelKey, Guid scopeId, [FromQuery] FilterParams filterParams, CancellationToken cancellationToken = default)
    {
        var result = await _people.ListAsync(levelKey, scopeId, filterParams, cancellationToken);
        if (result.Success && result.Data is not null)
        {
            AddPaginationHeaders(result.Data);
        }

        return ToActionResult(result);
    }

    /// <summary>
    /// The scope's implicit role (GU-116): the role every member of the parent scope holds here, or
    /// null for none. Anyone who may enter the scope may read it; 404 <c>SCOPE_NOT_FOUND</c> otherwise.
    /// </summary>
    [HttpGet("{levelKey}/{scopeId:guid}/implicit-role")]
    public async Task<ActionResult<OperationResult<ImplicitRoleDto?>>> GetImplicitRole(
        string levelKey, Guid scopeId, CancellationToken cancellationToken = default)
        => ToActionResult(await _access.GetImplicitRoleAsync(levelKey, scopeId, cancellationToken));

    /// <summary>
    /// Sets the scope's implicit role, or clears it with `{ "roleId": null }` (GU-116). Needs the right to
    /// grant the role at the scope; 400 <c>SCOPE_HAS_NO_PARENT</c>, <c>ROLE_IS_BUILT_IN</c> or
    /// <c>ROLE_NOT_ASSIGNABLE_HERE</c>; 403 without the right.
    /// </summary>
    [HttpPut("{levelKey}/{scopeId:guid}/implicit-role")]
    public async Task<ActionResult<OperationResult<ImplicitRoleDto?>>> SetImplicitRole(
        string levelKey, Guid scopeId, [FromBody] SetImplicitRoleDto request, CancellationToken cancellationToken = default)
        => ToActionResult(await _access.SetImplicitRoleAsync(levelKey, scopeId, request?.RoleId, cancellationToken));
}
