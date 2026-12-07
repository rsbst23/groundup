namespace GroundUp.Auth.Core.Abstractions;

using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Results;

/// <summary>
/// Service contract used by the setup wizard to provision the first System Admin
/// user in the auth-module database. Performs User + UserTenant + System Admin
/// role assignment in a single transaction with explicit existence checks for
/// idempotent retry support.
/// </summary>
public interface IIdentityBootstrapService
{
    /// <summary>
    /// Idempotently provisions the first System Admin user in the GroundUp database.
    /// Uses explicit existence checks before each insert so retries on a partially-
    /// completed state do not throw primary-key or unique-constraint violations.
    /// </summary>
    Task<OperationResult<BootstrapAdminResultDto>> ProvisionFirstSuperAdminAsync(
        ProvisionFirstSuperAdminRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns true if at least one user with the System Admin role exists in the database.
    /// Used by the setup wizard's status endpoint and Complete-step preconditions.
    /// </summary>
    Task<bool> HasSuperAdminAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the user ID of the first user with the System Admin role, or null if none exists.
    /// Used by the setup wizard's CompleteSetupAsync to pass the completing user's ID to the bootstrap state service.
    /// </summary>
    Task<Guid?> GetSuperAdminUserIdAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns true if the System scope level is in the database (GU-105: the first admin's
    /// membership and System Admin assignment are at the System scope; there is no System tenant).
    /// Used by the setup wizard to validate preconditions before first-admin creation.
    /// </summary>
    Task<bool> HasSystemLevelAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns true if the System Admin role exists in the auth database.
    /// Used by the setup wizard to validate preconditions before first-admin creation.
    /// </summary>
    Task<bool> HasSuperAdminRoleAsync(CancellationToken cancellationToken = default);
}
