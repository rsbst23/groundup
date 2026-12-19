using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Setup;
using GroundUp.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.ClientKeys;

/// <summary>
/// The setup wizard's side of the client keys (GU-143 design §9). Signed in to Keycloak's master realm, the wizard is
/// the only one that can write every client, so it is also the way back when the keys and Keycloak are out of step
/// (G2) or the Active key cannot be decrypted (G3), and the only one that can rotate the provisioning client's key (D10).
/// Scoped: <see cref="PrepareAsync"/> remembers what the provisioning client is given for <see cref="CompleteAsync"/>.
/// </summary>
public sealed class SetupClientKeys : ISetupClientKeys
{
    private readonly IClientKeyRepository _keys;
    private readonly ClientKeyRotator _rotator;
    private readonly IClientAssertionSigner _signer;
    private readonly ISettingsService _settings;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<SetupClientKeys> _logger;
    private HashSet<string>? _provisioningKids;

    /// <summary>
    /// Initializes a new instance of <see cref="SetupClientKeys"/>.
    /// </summary>
    public SetupClientKeys(
        IClientKeyRepository keys,
        ClientKeyRotator rotator,
        IClientAssertionSigner signer,
        ISettingsService settings,
        IUnitOfWork unitOfWork,
        ILogger<SetupClientKeys> logger)
    {
        _keys = keys;
        _rotator = rotator;
        _signer = signer;
        _settings = settings;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<SetupClientKeySets> PrepareAsync(bool replaceProvisioningKey, bool immediately, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        await EnsureUsableActiveAsync(ClientKeyPurpose.KeycloakClients, now, cancellationToken);
        var provisioningCreated = await EnsureUsableActiveAsync(ClientKeyPurpose.Provisioning, now, cancellationToken);

        if (!provisioningCreated && await _keys.GetNewAsync(ClientKeyPurpose.Provisioning, cancellationToken) is null
            && (replaceProvisioningKey || await ProvisioningKeyDueAsync(now, cancellationToken)))
        {
            await _rotator.CreateAsync(ClientKeyPurpose.Provisioning, ClientKeyStatus.New, now, cancellationToken);
        }

        var clients = await _keys.ListPublishedAsync(ClientKeyPurpose.KeycloakClients, cancellationToken);
        var provisioning = ProvisioningSet(await _keys.ListPublishedAsync(ClientKeyPurpose.Provisioning, cancellationToken), immediately);
        _provisioningKids = provisioning.Select(k => k.Kid).ToHashSet(StringComparer.Ordinal);

        return new SetupClientKeySets(
            PublishedClientKeys.ToJwksDocument(PublishedClientKeys.ToJwks(clients)),
            PublishedClientKeys.ToJwksDocument(PublishedClientKeys.ToJwks(provisioning)));
    }

    /// <inheritdoc />
    public async Task CompleteAsync(CancellationToken cancellationToken = default)
    {
        if (_provisioningKids is null)
        {
            throw new InvalidOperationException("PrepareAsync must run first.");
        }

        var now = DateTime.UtcNow;
        if (await _keys.GetNewAsync(ClientKeyPurpose.Provisioning, cancellationToken) is { } fresh && _provisioningKids.Contains(fresh.Kid))
        {
            // The wizard just wrote it to the provisioning client: it is published, and can sign from now on
            await _keys.MarkPublishedAsync(fresh.Id, now, cancellationToken);
            await _unitOfWork.ExecuteInTransactionAsync(
                ct => _keys.ActivateAsync(fresh.Id, ClientKeyPurpose.Provisioning, now, ct), cancellationToken);
            _logger.LogInformation("Provisioning client key {Kid} is Active", fresh.Kid);
        }

        // Keys the provisioning client no longer carries are Retired: erased ones (G10), and with immediately the one replaced
        foreach (var gone in (await _keys.ListPublishedAsync(ClientKeyPurpose.Provisioning, cancellationToken))
                     .Where(k => k.Status == ClientKeyStatus.Retiring && !_provisioningKids.Contains(k.Kid)))
        {
            if (await _keys.RetireAsync(gone.Id, now, cancellationToken))
            {
                _logger.LogInformation("Provisioning client key {Kid} removed from its client and Retired", gone.Kid);
            }
        }

        // Every instance reads the keys again on its next call
        _signer.Invalidate(ClientKeyPurpose.KeycloakClients);
        _signer.Invalidate(ClientKeyPurpose.Provisioning);
    }

    /// <summary>
    /// An Active key of <paramref name="purpose"/> that can sign: the first one created when there is none, a new one in
    /// place of one that cannot sign (G3). True when a key was created.
    /// </summary>
    private async Task<bool> EnsureUsableActiveAsync(ClientKeyPurpose purpose, DateTime now, CancellationToken cancellationToken)
    {
        if (await _keys.GetActiveAsync(purpose, cancellationToken) is not null)
        {
            _signer.Invalidate(purpose);
            var probe = await _signer.CreateAsync(purpose, "setup-probe", "setup-probe", cancellationToken);
            if (probe.Success)
            {
                return false;
            }

            _logger.LogWarning(
                "The Active client key for {Purpose} cannot sign (the master key may have changed); it is retired and replaced", purpose);
            await _keys.RetireActiveAsync(purpose, now, cancellationToken);
        }

        var created = await _rotator.CreateAsync(purpose, ClientKeyStatus.Active, now, cancellationToken)
            ?? throw new InvalidOperationException(
                $"No client key could be created for {purpose}: check {ClientKeySettingKeys.Provider} and {ClientKeySettingKeys.Algorithm}.");
        _logger.LogInformation("Client key {Kid} created for {Purpose} by the setup wizard", created.Kid, purpose);
        return true;
    }

    private async Task<bool> ProvisioningKeyDueAsync(DateTime now, CancellationToken cancellationToken)
    {
        var active = await _keys.GetActiveAsync(ClientKeyPurpose.Provisioning, cancellationToken);
        var warning = await _settings.GetAsync<int>(ClientKeySettingKeys.WarningDays, cancellationToken);
        var days = warning.Success && warning.Data > 0 ? warning.Data : ClientKeySettingKeys.WarningDaysDefault;
        return active is not null && now >= active.RotationDueAt.AddDays(-days);
    }

    /// <summary>
    /// What the provisioning client carries after this run: its New and Active keys and the Retiring ones still able to
    /// sign; with <paramref name="immediately"/> and a New key, only the New key.
    /// </summary>
    private static List<StoredClientKeyDto> ProvisioningSet(IReadOnlyList<StoredClientKeyDto> published, bool immediately)
    {
        var fresh = published.FirstOrDefault(k => k.Status == ClientKeyStatus.New);
        if (immediately && fresh is not null)
        {
            return [fresh];
        }

        return published.Where(k => k.Status != ClientKeyStatus.Retiring || k.ProviderReference is not null).ToList();
    }
}
