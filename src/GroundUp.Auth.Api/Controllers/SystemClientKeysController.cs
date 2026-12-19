using GroundUp.Api.Controllers;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;

namespace GroundUp.Auth.Api.Controllers;

/// <summary>
/// The keys the API signs in to the identity provider with (GU-143 design §8): list, Rotate now, import, and the repair
/// of the Keycloak clients with a master admin's sign-in. System Admins
/// only, enforced by <see cref="IClientKeyAdministrationService"/>. No response carries private key material.
/// </summary>
[Route("api/system/client-keys")]
public sealed class SystemClientKeysController : BaseController
{
    /// <summary>The largest import body accepted: a PEM private key is a few kilobytes at most (G9).</summary>
    public const int MaxImportBodyBytes = 16 * 1024;

    private readonly IClientKeyAdministrationService _service;

    /// <summary>
    /// Initializes a new instance of <see cref="SystemClientKeysController"/>.
    /// </summary>
    public SystemClientKeysController(IClientKeyAdministrationService service)
    {
        _service = service;
    }

    /// <summary>Every key with its history (Retired ones included), and how the rotation stands.</summary>
    [HttpGet]
    public async Task<ActionResult<OperationResult<ClientKeysOverviewDto>>> Get(CancellationToken cancellationToken = default)
        => ToActionResult(await _service.GetOverviewAsync(cancellationToken));

    /// <summary>
    /// Rotates the key now. With <c>immediately</c> the old key is removed from every client at once (a compromised
    /// key; a sign-in in flight on another instance may fail once). 409 while a rotation is in progress.
    /// </summary>
    [HttpPost("rotate")]
    public async Task<ActionResult<OperationResult<ClientKeysOverviewDto>>> Rotate(
        [FromBody] RotateClientKeysDto? request, CancellationToken cancellationToken = default)
        => ToActionResult(await _service.RotateAsync(request?.Immediately ?? false, cancellationToken));

    /// <summary>
    /// Replaces the key with one the deployment supplies (PEM <c>PRIVATE KEY</c>, PKCS#8, P-256 or RSA 3072+). The body
    /// is never logged; the response has the key's id, algorithm and public key only.
    /// </summary>
    [HttpPost("import")]
    [RequestSizeLimit(MaxImportBodyBytes)]
    public async Task<ActionResult<OperationResult<ClientKeysOverviewDto>>> Import(
        [FromBody] ImportClientKeyDto request, CancellationToken cancellationToken = default)
        => ToActionResult(await _service.ImportAsync(request.PrivateKeyPem, cancellationToken));

    /// <summary>
    /// Repairs the Keycloak clients with a Keycloak master admin's username and password, used for this request only
    /// (never stored or logged): what the setup step keycloak-bootstrap does, after setup. Optionally gives the
    /// provisioning client a new key (<c>replaceProvisioningKey</c>, with <c>immediately</c> for a compromised one).
    /// </summary>
    [HttpPost("repair")]
    public async Task<ActionResult<OperationResult<ClientKeysOverviewDto>>> Repair(
        [FromBody] RepairClientKeysDto request, CancellationToken cancellationToken = default)
        => ToActionResult(await _service.RepairAsync(request, cancellationToken));
}
