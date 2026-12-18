using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Bootstrap;

/// <summary>
/// Provisions the first System Admin user for the setup wizard. The decisions live here (missing role,
/// idempotent retry, conflicting attributes); the writes go through
/// <see cref="IIdentityBootstrapRepository.EnsureSuperAdminAsync"/>, which creates the user, membership
/// and role assignment in one transaction with existence checks, so a partial failure can be retried.
/// </summary>
public sealed class IdentityBootstrapService : IIdentityBootstrapService
{
    private readonly IIdentityBootstrapRepository _repository;
    private readonly IScopeLevelRegistry _levels;
    private readonly ILogger<IdentityBootstrapService> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="IdentityBootstrapService"/>.
    /// </summary>
    /// <param name="repository">System-level data access for first-run setup.</param>
    /// <param name="levels">The scope levels (the System level must exist).</param>
    /// <param name="logger">Logger for diagnostic output.</param>
    public IdentityBootstrapService(
        IIdentityBootstrapRepository repository,
        IScopeLevelRegistry levels,
        ILogger<IdentityBootstrapService> logger)
    {
        _repository = repository;
        _levels = levels;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<OperationResult<BootstrapAdminResultDto>> ProvisionFirstSuperAdminAsync(
        ProvisionFirstSuperAdminRequest request,
        CancellationToken cancellationToken = default)
    {
        // 1. The System Admin role must exist (created by the level Admin seeder)
        var superAdminRoleId = await _repository.FindRoleIdByNameAsync(AuthRoleNames.SystemAdmin, cancellationToken);
        if (superAdminRoleId is null)
        {
            _logger.LogError("The System Admin role is missing from the database. Verify the auth seeders have run.");
            return OperationResult<BootstrapAdminResultDto>.Fail(
                "The System Admin role is missing. Verify the auth seeders have run.", 500);
        }

        // 2. An existing user with this email is either a retry (same display name) or a conflict
        var existingUser = await _repository.FindUserByEmailAsync(request.Email, cancellationToken);
        if (existingUser is not null)
        {
            if (existingUser.DisplayName == request.DisplayName)
            {
                _logger.LogInformation(
                    "System Admin user {UserId} already exists with matching attributes. Returning idempotent success.",
                    existingUser.Id);

                return OperationResult<BootstrapAdminResultDto>.Ok(
                    new BootstrapAdminResultDto(existingUser.Id, existingUser.Email, AlreadyExisted: true));
            }

            _logger.LogWarning(
                "System Admin user {UserId} already exists with the same email but a conflicting display name.",
                existingUser.Id);

            return OperationResult<BootstrapAdminResultDto>.Fail(
                "A System Admin user already exists with conflicting attributes.",
                409,
                ErrorCodes.Conflict);
        }

        // 3. Create user, membership and role assignment (one transaction, existence checks before each insert)
        var ensureResult = await _repository.EnsureSuperAdminAsync(
            new SuperAdminRecord(request.Email, request.DisplayName, request.ExternalUserId, request.TenantId, superAdminRoleId.Value),
            cancellationToken);

        if (!ensureResult.Success)
        {
            _logger.LogWarning(
                "Unique constraint violation while provisioning the System Admin user at scope {TenantId}.",
                request.TenantId);

            return ensureResult.AsFailure<BootstrapAdminResultDto>();
        }

        _logger.LogInformation(
            "Provisioned System Admin user {UserId} at scope {TenantId}.",
            ensureResult.Data, request.TenantId);

        return OperationResult<BootstrapAdminResultDto>.Ok(
            new BootstrapAdminResultDto(ensureResult.Data, request.Email, AlreadyExisted: false));
    }

    /// <inheritdoc />
    public Task<bool> HasSuperAdminAsync(CancellationToken cancellationToken = default)
        => _repository.AnyUserHasRoleAsync(AuthRoleNames.SystemAdmin, cancellationToken);

    /// <inheritdoc />
    public Task<Guid?> GetSuperAdminUserIdAsync(CancellationToken cancellationToken = default)
        => _repository.GetFirstUserIdWithRoleAsync(AuthRoleNames.SystemAdmin, cancellationToken);

    /// <inheritdoc />
    public async Task<bool> HasSystemLevelAsync(CancellationToken cancellationToken = default)
        => await _levels.GetAsync(ScopeLevelKeys.System, cancellationToken) is not null;

    /// <inheritdoc />
    public Task<bool> HasSuperAdminRoleAsync(CancellationToken cancellationToken = default)
        => _repository.RoleExistsAsync(AuthRoleNames.SystemAdmin, cancellationToken);
}
