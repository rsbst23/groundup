using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Services.ClientKeys;

/// <summary>
/// System Admins' view and control of the keys the API signs in to the identity provider with (GU-143 design §6.6,
/// §7, §8). Every method checks System Admin itself, so an SDK caller meets the same rule as the API
/// (403 <c>SYSTEM_ADMIN_REQUIRED</c>). No response ever carries private key material.
/// </summary>
public interface IClientKeyAdministrationService
{
    /// <summary>Every key with its history, and how the rotation stands.</summary>
    Task<OperationResult<ClientKeysOverviewDto>> GetOverviewAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Rotates the Keycloak clients' key now: a new key with the current provider and algorithm settings, published to
    /// every client, then made Active. With <paramref name="immediately"/> the old key is also removed from every client
    /// without the grace period (a compromised key). Runs inline for up to a minute; a step that cannot finish in time
    /// is completed by the background run. 409 <c>CONFLICT</c> while another rotation is in progress.
    /// </summary>
    Task<OperationResult<ClientKeysOverviewDto>> RotateAsync(bool immediately, CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces the Keycloak clients' key with one the deployment supplies (PEM <c>PRIVATE KEY</c>, PKCS#8): checked,
    /// stored as a New imported key, published to every client and made Active as <see cref="RotateAsync"/> does.
    /// 400 <c>CLIENT_KEY_INVALID</c> for anything but P-256 or RSA of at least 3072 bits, or a key already in use.
    /// </summary>
    Task<OperationResult<ClientKeysOverviewDto>> ImportAsync(string? privateKeyPem, CancellationToken cancellationToken = default);
}
