using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Enterprise;

/// <summary>
/// Keeps enterprise organizations and their realms tidy (GU-69): removes creations that did not finish (design §9),
/// and keeps realms' session times and password length in step with the settings (design §9a). Every step is
/// idempotent, so several instances may run it at once.
/// </summary>
internal sealed class EnterpriseRealmMaintenance
{
    private readonly IEnterpriseOrganizationRepository _repository;
    private readonly IIdentityProviderProvisioner _provisioner;
    private readonly EnterpriseRealmSettingsResolver _settings;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<EnterpriseRealmMaintenance> _logger;

    public EnterpriseRealmMaintenance(
        IEnterpriseOrganizationRepository repository,
        IIdentityProviderProvisioner provisioner,
        EnterpriseRealmSettingsResolver settings,
        IUnitOfWork unitOfWork,
        ILogger<EnterpriseRealmMaintenance> logger)
    {
        _repository = repository;
        _provisioner = provisioner;
        _settings = settings;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    /// <summary>Whether the provisioning credential is configured; without it there is nothing to maintain.</summary>
    public bool IsConfigured => _provisioner.IsConfigured;

    /// <summary>
    /// Removes the organizations still in Provisioning that started before <paramref name="startedBefore"/>: the realm
    /// first, then the rows. When the realm cannot be deleted the rows stay, so the next sweep tries again. The rows'
    /// removal is conditional on the organization still being in Provisioning, so one finishing now is not touched.
    /// </summary>
    /// <returns>How many were removed.</returns>
    public async Task<int> RemoveStaleAsync(DateTime startedBefore, CancellationToken cancellationToken)
    {
        var removed = 0;
        foreach (var tenant in await _repository.ListStaleProvisioningAsync(startedBefore, cancellationToken))
        {
            if (tenant.RealmName is { } realmName)
            {
                var deleted = await _provisioner.DeleteRealmAsync(realmName, cancellationToken);
                if (!deleted.Success)
                {
                    _logger.LogWarning(
                        "Provisioning sweep: realm {RealmName} of {TenantId} could not be deleted ({Reason}); trying again next time",
                        realmName, tenant.Id, deleted.Message);
                    continue;
                }
            }

            var rows = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var result = await _repository.RemoveProvisioningAsync(tenant.Id, ct);
                if (!result.Success)
                {
                    throw new EnterpriseAbortException(result);
                }
            }, cancellationToken);
            if (rows.Success)
            {
                removed++;
                _logger.LogWarning(
                    "Provisioning sweep: removed {TenantId} and realm {RealmName}, left in Provisioning since {StartedAt}",
                    tenant.Id, tenant.RealmName, startedBefore);
            }
        }

        return removed;
    }

    /// <summary>Brings one Active organization's realm in step with its settings; nothing when it already is.</summary>
    /// <returns>Whether the realm was changed.</returns>
    public async Task<OperationResult<bool>> SyncAsync(TenantDto tenant, CancellationToken cancellationToken)
    {
        if (!tenant.IsActive || tenant.RealmName is not { } realmName)
        {
            return OperationResult<bool>.Ok(false);
        }

        var wanted = await _settings.GetAsync(tenant.Id, cancellationToken);
        var current = await _provisioner.GetRealmSettingsAsync(realmName, cancellationToken);
        if (!current.Success)
        {
            return current.AsFailure<bool>();
        }

        if (current.Data == wanted)
        {
            return OperationResult<bool>.Ok(false);
        }

        var updated = await _provisioner.UpdateRealmSettingsAsync(realmName, wanted, cancellationToken);
        if (!updated.Success)
        {
            return updated.AsFailure<bool>();
        }

        _logger.LogInformation("Realm {RealmName} of {TenantId} brought in step with the settings", realmName, tenant.Id);
        return OperationResult<bool>.Ok(true);
    }

    /// <summary>
    /// Closes registration in the organization's realm once its first admin has accepted (GU-69 part 2, design §7), and
    /// records it. Idempotent; a failure is logged and returned, and the sweep tries again.
    /// </summary>
    public async Task<OperationResult> CloseRegistrationAsync(TenantDto tenant, CancellationToken cancellationToken)
    {
        if (tenant.RealmName is not { } realmName)
        {
            return OperationResult.Ok();
        }

        var closed = await _provisioner.SetRegistrationAllowedAsync(realmName, false, cancellationToken);
        if (!closed.Success)
        {
            _logger.LogWarning(
                "Registration in realm {RealmName} of {TenantId} could not be closed ({Reason}); the sweep tries again",
                realmName, tenant.Id, closed.Message);
            return closed;
        }

        await _repository.MarkRegistrationClosedAsync(tenant.Id, DateTime.UtcNow, cancellationToken);
        _logger.LogInformation("Registration closed in realm {RealmName} of {TenantId}", realmName, tenant.Id);
        return OperationResult.Ok();
    }

    /// <summary>
    /// <see cref="CloseRegistrationAsync"/> for every organization whose first admin accepted and whose realm is not yet
    /// known to be closed. One that fails is logged and the others still run.
    /// </summary>
    /// <returns>How many were closed.</returns>
    public async Task<int> CloseAllRegistrationAsync(CancellationToken cancellationToken)
    {
        var closed = 0;
        foreach (var tenant in await _repository.ListRegistrationToCloseAsync(cancellationToken))
        {
            try
            {
                if ((await CloseRegistrationAsync(tenant, cancellationToken)).Success)
                {
                    closed++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Registration in realm {RealmName} of {TenantId} could not be closed", tenant.RealmName, tenant.Id);
            }
        }

        return closed;
    }

    /// <summary>
    /// <see cref="SyncAsync"/> for every Active enterprise organization, and registration kept closed where it was closed
    /// (a realm changed by hand). One that fails is logged and the others still run.
    /// </summary>
    /// <returns>How many realms were changed.</returns>
    public async Task<int> SyncAllAsync(CancellationToken cancellationToken)
    {
        var changed = 0;
        foreach (var tenant in await _repository.ListActiveAsync(cancellationToken))
        {
            try
            {
                if (tenant.RegistrationClosedAt is not null)
                {
                    var stillClosed = await _provisioner.SetRegistrationAllowedAsync(tenant.RealmName!, false, cancellationToken);
                    if (!stillClosed.Success)
                    {
                        _logger.LogWarning("Registration in realm {RealmName} of {TenantId} could not be kept closed: {Reason}",
                            tenant.RealmName, tenant.Id, stillClosed.Message);
                    }
                }

                var result = await SyncAsync(tenant, cancellationToken);
                if (result is { Success: true, Data: true })
                {
                    changed++;
                }
                else if (!result.Success)
                {
                    _logger.LogWarning("Realm {RealmName} of {TenantId} could not be brought in step: {Reason}",
                        tenant.RealmName, tenant.Id, result.Message);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Realm {RealmName} of {TenantId} could not be brought in step", tenant.RealmName, tenant.Id);
            }
        }

        return changed;
    }
}
