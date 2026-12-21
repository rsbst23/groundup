using GroundUp.Api.Controllers;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services.Enterprise;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;

namespace GroundUp.Auth.Api.Controllers;

/// <summary>
/// How people sign in to the caller's current enterprise organization (GU-69 part 2): who may join at their first
/// sign-in, and the company's identity provider. A thin HTTP adapter: <c>auth.sign-in.read</c> and
/// <c>auth.sign-in.update</c> are enforced by <see cref="IOrganizationSignInService"/>.
/// </summary>
[Route("api/organizations/sign-in")]
public sealed class OrganizationSignInController : BaseController
{
    private readonly IOrganizationSignInService _service;

    /// <summary>
    /// Initializes a new instance of <see cref="OrganizationSignInController"/>.
    /// </summary>
    public OrganizationSignInController(IOrganizationSignInService service)
    {
        _service = service;
    }

    /// <summary>The organization's join policy, company sign-in and realm console address.</summary>
    [HttpGet]
    public async Task<ActionResult<OperationResult<OrganizationSignInDto>>> Get(CancellationToken cancellationToken = default)
        => ToActionResult(await _service.GetAsync(cancellationToken));

    /// <summary>Changes the join policy and the company sign-in (the console address in the body is ignored).</summary>
    [HttpPut]
    public async Task<ActionResult<OperationResult<OrganizationSignInDto>>> Update(
        [FromBody] OrganizationSignInDto request, CancellationToken cancellationToken = default)
        => ToActionResult(await _service.UpdateAsync(request, cancellationToken));
}
