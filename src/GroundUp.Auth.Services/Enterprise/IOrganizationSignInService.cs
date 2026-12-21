using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Attributes;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Services.Enterprise;

/// <summary>
/// How people sign in to the current enterprise organization (GU-69 part 2, design §10): who may join at their first
/// sign-in, and the company's identity provider sign-in goes straight to. Registered through the authorization proxy:
/// reading needs <c>auth.sign-in.read</c>, changing <c>auth.sign-in.update</c> (the organization's Tenant Admins have
/// both). A standard organization has neither: 422 <c>ENTERPRISE_ONLY</c>.
/// </summary>
public interface IOrganizationSignInService
{
    /// <summary>The current organization's sign-in, with the address of its realm's console.</summary>
    [RequiresPermission(PermissionKeysAuth.SignInRead)]
    Task<OperationResult<OrganizationSignInDto>> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes the current organization's join policy and identity provider alias (an empty alias clears it). 400 with
    /// field errors for an unknown policy or an alias Keycloak would not accept.
    /// </summary>
    [RequiresPermission(PermissionKeysAuth.SignInUpdate)]
    Task<OperationResult<OrganizationSignInDto>> UpdateAsync(OrganizationSignInDto request, CancellationToken cancellationToken = default);
}
