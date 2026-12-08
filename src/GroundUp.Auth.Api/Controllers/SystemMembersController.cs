using GroundUp.Api.Controllers;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services.Membership;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;

namespace GroundUp.Auth.Api.Controllers;

/// <summary>
/// System members (GU-105 design �8.1), whatever the caller's current scope: list, add an existing
/// user by email, remove. System Admins only, enforced by <see cref="IMemberManagementService"/>.
/// Giving a System member a System role goes through <c>POST /api/members/{userId}/roles/{roleId}</c>
/// at the System scope.
/// </summary>
[Route("api/system/members")]
public sealed class SystemMembersController : BaseController
{
    private readonly IMemberManagementService _memberManagementService;

    /// <summary>
    /// Initializes a new instance of <see cref="SystemMembersController"/>.
    /// </summary>
    public SystemMembersController(IMemberManagementService memberManagementService)
    {
        _memberManagementService = memberManagementService;
    }

    /// <summary>
    /// Lists the System members with their System roles. Accepts <c>FilterParams</c> as
    /// <c>GET /api/members</c>; pagination metadata is also returned in the X-Total-Count, X-Page-Number,
    /// X-Page-Size and X-Total-Pages headers.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<OperationResult<PaginatedData<TenantMemberDto>>>> List(
        [FromQuery] FilterParams filterParams,
        CancellationToken cancellationToken = default)
    {
        var result = await _memberManagementService.ListSystemMembersAsync(filterParams, cancellationToken);
        if (result.Success && result.Data is not null)
        {
            AddPaginationHeaders(result.Data);
        }

        return ToActionResult(result);
    }

    /// <summary>
    /// Adds a user who has signed in at least once as a System member. 201 when added, 200 when already
    /// a member or reactivated; 404 for an unknown email.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<OperationResult<MembershipDto>>> Add(
        [FromBody] AddSystemMemberDto request, CancellationToken cancellationToken = default)
        => ToActionResult(await _memberManagementService.AddSystemMemberAsync(request.Email, cancellationToken));

    /// <summary>
    /// Removes a System member and their System roles; the last active System Admin cannot be removed
    /// (409 <c>LAST_SUPERADMIN</c>).
    /// </summary>
    [HttpDelete("{userId:guid}")]
    public async Task<ActionResult<OperationResult>> Remove(Guid userId, CancellationToken cancellationToken = default)
        => ToActionResult(await _memberManagementService.RemoveSystemMemberAsync(userId, cancellationToken));
}
