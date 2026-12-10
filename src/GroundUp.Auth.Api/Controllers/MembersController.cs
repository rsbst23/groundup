using GroundUp.Api.Controllers;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services.Membership;
using GroundUp.Auth.Services.Roles;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;

namespace GroundUp.Auth.Api.Controllers;

/// <summary>
/// Member administration for the caller's current scope (GU-68, GU-105): list, add and remove members,
/// grant and remove roles (at the current scope or one below it, with `?level=&scope=`). A thin HTTP adapter: the permissions and role rules are enforced by
/// <see cref="IMemberManagementService"/> and <see cref="IUserRoleService"/>, so SDK callers get the
/// same checks. Under <c>/api</c>, so the host/token tenant check applies.
/// </summary>
[Route("api/members")]
public sealed class MembersController : BaseController
{
    private readonly IMemberManagementService _memberManagementService;
    private readonly IUserRoleService _userRoleService;

    /// <summary>
    /// Initializes a new instance of <see cref="MembersController"/>.
    /// </summary>
    public MembersController(IMemberManagementService memberManagementService, IUserRoleService userRoleService)
    {
        _memberManagementService = memberManagementService;
        _userRoleService = userRoleService;
    }

    /// <summary>
    /// Lists the tenant's Active and Pending members with their roles. Needs <c>auth.members.read</c>.
    /// Accepts <c>FilterParams</c>: <c>sortBy</c> (email, displayName, status), <c>filters[status]</c>,
    /// <c>searchTerm</c> (email, display name); other fields are ignored.
    /// Pagination metadata is also returned in the X-Total-Count, X-Page-Number, X-Page-Size and
    /// X-Total-Pages headers.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<OperationResult<PaginatedData<TenantMemberDto>>>> List(
        [FromQuery] FilterParams filterParams,
        CancellationToken cancellationToken = default)
    {
        var result = await _memberManagementService.ListMembersAsync(filterParams, cancellationToken);
        if (result.Success && result.Data is not null)
        {
            AddPaginationHeaders(result.Data);
        }

        return ToActionResult(result);
    }

    /// <summary>
    /// One Active or Pending member of the tenant, as a row of the members list (GU-103). Needs
    /// <c>auth.members.read</c>. 404 when the user is not a member.
    /// </summary>
    [HttpGet("{userId:guid}")]
    public async Task<ActionResult<OperationResult<TenantMemberDto>>> Get(Guid userId, CancellationToken cancellationToken = default)
        => ToActionResult(await _memberManagementService.GetMemberAsync(userId, cancellationToken));

    /// <summary>
    /// Explains a member's permissions (GU-103): every catalogue permission with its outcome
    /// (Allowed, Denied, NotGranted), the reason and the grants behind it. Optional <c>tenantId</c>
    /// explains a tenant below the current one, counting its parents. Needs <c>auth.members.read</c>
    /// and <c>auth.permissions.read</c>. Accepts <c>FilterParams</c>: <c>sortBy</c> (key, name, module,
    /// effect), <c>filters[module]</c>, <c>filters[effect]</c>, <c>searchTerm</c> (key, name). 404 when the
    /// user is not a member or the tenant is not the current one or below it. Pagination metadata is
    /// also returned in the X-Total-Count, X-Page-Number, X-Page-Size and X-Total-Pages headers.
    /// </summary>
    [HttpGet("{userId:guid}/permissions")]
    public async Task<ActionResult<OperationResult<PaginatedData<EffectivePermissionDto>>>> Permissions(
        Guid userId,
        [FromQuery] FilterParams filterParams,
        [FromQuery] Guid? tenantId = null,
        [FromQuery] string? level = null,
        [FromQuery] Guid? scope = null,
        CancellationToken cancellationToken = default)
    {
        var at = Target(level, scope);
        var result = at is not null
            ? await _memberManagementService.GetEffectivePermissionsAsync(userId, filterParams, at, cancellationToken)
            : await _memberManagementService.GetEffectivePermissionsAsync(userId, filterParams, tenantId, cancellationToken);
        if (result.Success && result.Data is not null)
        {
            AddPaginationHeaders(result.Data);
        }

        return ToActionResult(result);
    }

    /// <summary>
    /// Adds an existing user as a member of the current scope (GU-105). The user must meet the level's
    /// membership rule (an Active member of the scope above, or of any scope above; 400
    /// <c>INVITATION_REQUIRED</c> under rule None); refused at System and directly under it (people join an organization
    /// through invitations and join links). Needs <c>auth.members.manage</c> here, or above together with
    /// <c>auth.scopes.manage-below</c>. 201 when added, 200 when already a member or reactivated; 409
    /// <c>NOT_A_MEMBER</c>.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<OperationResult<MembershipDto>>> Add(
        [FromBody] AddMemberDto request, CancellationToken cancellationToken = default)
        => ToActionResult(await _memberManagementService.AddMemberAsync(request.UserId, cancellationToken));

    /// <summary>
    /// The people who could be added at the current scope (GU-105 task 13): members of the scope above,
    /// or of any scope above, depending on the level's membership rule, who are not members here yet,
    /// each with the nearest scope above where they are a member. Same rights as adding. Accepts
    /// <c>FilterParams</c>: <c>sortBy</c> (email, displayName), <c>searchTerm</c> (email, display name).
    /// Pagination metadata is also returned in the X-Total-Count, X-Page-Number, X-Page-Size and
    /// X-Total-Pages headers.
    /// </summary>
    [HttpGet("candidates")]
    public async Task<ActionResult<OperationResult<PaginatedData<AddableMemberDto>>>> Candidates(
        [FromQuery] FilterParams filterParams, CancellationToken cancellationToken = default)
    {
        var result = await _memberManagementService.ListAddableMembersAsync(filterParams, cancellationToken);
        if (result.Success && result.Data is not null)
        {
            AddPaginationHeaders(result.Data);
        }

        return ToActionResult(result);
    }

    /// <summary>
    /// The roles the caller may give at the current scope, by name (GU-105 task 13): for the add-members
    /// dialog of someone who manages members from above without reading the role list. Signed in.
    /// </summary>
    [HttpGet("grantable-roles")]
    public async Task<ActionResult<OperationResult<IReadOnlyList<EntityRefDto>>>> GrantableRoles(CancellationToken cancellationToken = default)
        => ToActionResult(await _userRoleService.ListGrantableRolesAsync(cancellationToken));

    /// <summary>
    /// Adds up to 100 people at the current scope, optionally giving each a role there (GU-105 task 13).
    /// The people who can be added are; the response lists every person with what happened
    /// (<c>added</c>, <c>roleGiven</c>, and the error of the step that failed). 400, 403 or 404 when
    /// nobody can be added here or the role cannot be given, before anyone is added.
    /// </summary>
    [HttpPost("bulk")]
    public async Task<ActionResult<OperationResult<IReadOnlyList<AddMemberOutcomeDto>>>> AddMany(
        [FromBody] AddMembersDto request, CancellationToken cancellationToken = default)
        => ToActionResult(await _memberManagementService.AddMembersAsync(request, cancellationToken));

    /// <summary>
    /// Removes a member from the current scope, and from every scope below it. Needs
    /// <c>auth.members.manage</c> here (or above with <c>auth.scopes.manage-below</c>), and the right to
    /// remove each role the member holds here.
    /// </summary>
    [HttpDelete("{userId:guid}")]
    public async Task<ActionResult<OperationResult>> Remove(Guid userId, CancellationToken cancellationToken = default)
        => ToActionResult(await _memberManagementService.RemoveMemberAsync(userId, cancellationToken));

    /// <summary>
    /// Grants a role to a member (source Manual), at the current scope or at <c>?level=&amp;scope=</c>
    /// (a scope at or below the current one; 404 otherwise).
    /// </summary>
    [HttpPost("{userId:guid}/roles/{roleId:guid}")]
    public async Task<ActionResult<OperationResult<UserRoleDto>>> AssignRole(
        Guid userId, Guid roleId, [FromQuery] string? level = null, [FromQuery] Guid? scope = null,
        CancellationToken cancellationToken = default)
        => ToActionResult(await _userRoleService.AssignRoleAsync(userId, roleId, Target(level, scope), cancellationToken));

    /// <summary>
    /// Removes a role from a member, whatever the source it was granted from, at the current scope or
    /// at <c>?level=&amp;scope=</c> (a scope at or below the current one; 404 otherwise).
    /// </summary>
    [HttpDelete("{userId:guid}/roles/{roleId:guid}")]
    public async Task<ActionResult<OperationResult>> RemoveRole(
        Guid userId, Guid roleId, [FromQuery] string? level = null, [FromQuery] Guid? scope = null,
        CancellationToken cancellationToken = default)
        => ToActionResult(await _userRoleService.RemoveRoleAsync(userId, roleId, Target(level, scope), cancellationToken));

    /// <summary>The scope named by <c>?level=&amp;scope=</c>, or null for the current scope.</summary>
    private static ScopeTargetDto? Target(string? level, Guid? scope)
        => level is null && scope is null ? null : new ScopeTargetDto(level ?? string.Empty, scope ?? Guid.Empty);
}
