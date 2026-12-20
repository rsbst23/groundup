using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Results;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Enterprise;

/// <summary>
/// Keeps an enterprise realm's console rights in step with the organization's TenantAdmins (GU-69 part 2, design §8):
/// every TenantAdmin may manage the realm's identity providers, nobody else may, and no realm user holds any other
/// console right. Every step is idempotent, so the acceptance, the role events and the daily check may all run it,
/// on several instances at once.
/// </summary>
internal sealed class EnterpriseConsoleRights
{
    private readonly IEnterpriseOrganizationRepository _repository;
    private readonly IIdentityProviderProvisioner _provisioner;
    private readonly ILogger<EnterpriseConsoleRights> _logger;

    public EnterpriseConsoleRights(
        IEnterpriseOrganizationRepository repository,
        IIdentityProviderProvisioner provisioner,
        ILogger<EnterpriseConsoleRights> logger)
    {
        _repository = repository;
        _provisioner = provisioner;
        _logger = logger;
    }

    /// <summary>
    /// Grants the identity-provider rights to TenantAdmins without them and removes them from everyone else; with
    /// <paramref name="removeOtherRights"/>, also removes (and warns about) every other console right in the realm.
    /// </summary>
    /// <returns>Failure when Keycloak could not be read or a change failed; the others are still tried.</returns>
    public async Task<OperationResult> ReconcileAsync(TenantDto tenant, bool removeOtherRights, CancellationToken cancellationToken)
    {
        if (!tenant.IsActive || tenant.RealmName is not { } realmName)
        {
            return OperationResult.Ok();
        }

        var wanted = (await _repository.ListTenantAdminIdentitiesAsync(tenant.Id, realmName, cancellationToken)).ToHashSet(StringComparer.Ordinal);
        var access = await _provisioner.GetConsoleAccessAsync(realmName, removeOtherRights, cancellationToken);
        if (!access.Success || access.Data is null)
        {
            _logger.LogWarning("Console rights of realm {RealmName} of {TenantId} could not be read: {Reason}",
                realmName, tenant.Id, access.Message);
            return access.AsFailure();
        }

        OperationResult? firstFailure = null;
        void Note(OperationResult result) => firstFailure ??= result.Success ? null : result;

        var granted = 0;
        foreach (var userId in wanted.Where(u => !access.Data.IdentityProviderAdmins.Contains(u)))
        {
            var result = await _provisioner.SetIdentityProviderAdminAsync(realmName, userId, true, cancellationToken);
            Note(result);
            granted += result.Success ? 1 : 0;
        }

        var removed = 0;
        foreach (var userId in access.Data.IdentityProviderAdmins.Concat(access.Data.PartialIdentityProviderAdmins)
                     .Where(u => !wanted.Contains(u)).Distinct())
        {
            var result = await _provisioner.SetIdentityProviderAdminAsync(realmName, userId, false, cancellationToken);
            Note(result);
            removed += result.Success ? 1 : 0;
        }

        foreach (var right in removeOtherRights ? access.Data.OtherRights : [])
        {
            // GroundUp grants none of these: the organization gave them itself (an identity provider mapper, say). Keycloak
            // refuses to remove the ones the provisioning client could not hold itself (realm-admin): the warning stays
            _logger.LogWarning("Realm {RealmName} of {TenantId}: a user holds console right {Right}, which GroundUp did not grant; removing it",
                realmName, tenant.Id, right.Right);
            Note(await _provisioner.RemoveConsoleRightAsync(realmName, right.UserId, right.Right, cancellationToken));
        }

        if (granted > 0 || removed > 0)
        {
            _logger.LogInformation("Console rights of realm {RealmName} of {TenantId}: {Granted} granted, {Removed} removed",
                realmName, tenant.Id, granted, removed);
        }

        return firstFailure ?? OperationResult.Ok();
    }

    /// <summary>
    /// <see cref="ReconcileAsync"/> with other rights removed, for every Active enterprise organization (the sweep's daily
    /// check). One that fails is logged and the others still run.
    /// </summary>
    public async Task ReconcileAllAsync(CancellationToken cancellationToken)
    {
        foreach (var tenant in await _repository.ListActiveAsync(cancellationToken))
        {
            try
            {
                await ReconcileAsync(tenant, removeOtherRights: true, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Console rights of realm {RealmName} of {TenantId} could not be checked", tenant.RealmName, tenant.Id);
            }
        }
    }
}
