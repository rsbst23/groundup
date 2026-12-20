using System.Text.Json;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Abstractions;
using GroundUp.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Services.ClientKeys;

/// <summary>
/// The client key rotation (GU-143 design §6): a small state machine on the key rows. Each
/// <see cref="AdvanceAsync"/> does the one step the current state needs and says what it did; callers repeat until
/// nothing changes. No step holds a lock across identity provider calls: creating and activating are guarded by the
/// unique indexes and conditional updates, publishing is idempotent (every instance writes the set it reads just
/// before), so several instances can run it at once (§6.4).
/// </summary>
public sealed class ClientKeyRotator
{
    private readonly IClientKeyRepository _keys;
    private readonly IEnterpriseOrganizationRepository _organizations;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISettingsService _settings;
    private readonly IReadOnlyDictionary<string, IClientKeyProvider> _providers;
    private readonly IClientKeyPublisher? _publisher;
    private readonly IOptionsMonitor<AuthOptions> _options;
    private readonly ILogger<ClientKeyRotator> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="ClientKeyRotator"/>. <paramref name="publisher"/> is null without an
    /// identity provider package; then only the steps that need no client run.
    /// </summary>
    public ClientKeyRotator(
        IClientKeyRepository keys,
        IEnterpriseOrganizationRepository organizations,
        IUnitOfWork unitOfWork,
        ISettingsService settings,
        IEnumerable<IClientKeyProvider> providers,
        IOptionsMonitor<AuthOptions> options,
        ILogger<ClientKeyRotator> logger,
        IClientKeyPublisher? publisher = null)
    {
        _keys = keys;
        _organizations = organizations;
        _unitOfWork = unitOfWork;
        _settings = settings;
        _providers = providers.ToDictionary(p => p.Name, StringComparer.Ordinal);
        _options = options;
        _logger = logger;
        _publisher = publisher;
    }

    /// <summary>
    /// Does the next step of <paramref name="purpose"/>'s rotation at <paramref name="now"/>.
    /// <paramref name="startRotation"/> starts one even when the Active key is not due (Rotate now);
    /// <paramref name="immediately"/> removes Retiring keys without the grace period (a compromised key).
    /// </summary>
    public async Task<ClientKeyRotationStep> AdvanceAsync(
        ClientKeyPurpose purpose, DateTime now, bool startRotation = false, bool immediately = false, CancellationToken cancellationToken = default)
    {
        var published = await _keys.ListPublishedAsync(purpose, cancellationToken);
        var active = published.FirstOrDefault(k => k.Status == ClientKeyStatus.Active);
        var fresh = published.FirstOrDefault(k => k.Status == ClientKeyStatus.New);

        if (purpose == ClientKeyPurpose.Provisioning)
        {
            // Its client is written only by the setup wizard (D10): here only the erase after the grace period
            return await EraseDueAsync(published, now, immediately, cancellationToken);
        }

        if (active is null && fresh is null)
        {
            // Null is also another instance saving the first key a moment earlier: then it exists
            return await CreateAsync(purpose, ClientKeyStatus.Active, now, cancellationToken) is not null
                || await _keys.GetActiveAsync(purpose, cancellationToken) is not null
                ? ClientKeyRotationStep.FirstKeyCreated
                : ClientKeyRotationStep.Blocked;
        }

        if (fresh is null && active is not null && (startRotation || (active.Origin == ClientKeyOrigin.Generated && now >= active.RotationDueAt)))
        {
            // (a) Another instance may create it at the same moment: the index keeps one, and both carry on with it
            return await CreateAsync(purpose, ClientKeyStatus.New, now, cancellationToken) is not null
                || await _keys.GetNewAsync(purpose, cancellationToken) is not null
                ? ClientKeyRotationStep.NewKeyCreated
                : ClientKeyRotationStep.Blocked;
        }

        if (fresh is not null && fresh.PublishedAt is null)
        {
            // (b)
            if (_publisher is null)
            {
                return ClientKeyRotationStep.Blocked;
            }

            var behind = await SyncAsync(published, state => state.Kids.Contains(fresh.Kid), cancellationToken);
            await RecordAsync(active, now, behind, cancellationToken);
            if (behind > 0)
            {
                _logger.LogInformation("Client key {Kid}: {Behind} clients do not carry it yet; retrying at the next run", fresh.Kid, behind);
                return ClientKeyRotationStep.PublishPending;
            }

            await _keys.MarkPublishedAsync(fresh.Id, now, cancellationToken);
            _logger.LogInformation("Client key {Kid} is on every client", fresh.Kid);
            return ClientKeyRotationStep.Published;
        }

        if (fresh is not null)
        {
            // (c)
            var activated = false;
            var transaction = await _unitOfWork.ExecuteInTransactionAsync(
                async ct => activated = await _keys.ActivateAsync(fresh.Id, purpose, now, ct), cancellationToken);
            if (!transaction.Success)
            {
                _logger.LogWarning("Client key {Kid} could not be activated: {Reason}", fresh.Kid, transaction.Message);
                return ClientKeyRotationStep.Blocked;
            }

            if (activated)
            {
                _logger.LogInformation("Client key {Kid} is Active; {OldKid} is Retiring", fresh.Kid, active?.Kid);
            }

            // Done here, or lost to another instance: either way the New key is Active now
            return ClientKeyRotationStep.Activated;
        }

        return await RetireDueAsync(published, now, immediately, cancellationToken);
    }

    /// <summary>
    /// The daily check (design §6.5): every client gets the purpose's published keys, whatever happened since (a
    /// realm created while the identity provider was down, a client changed by hand). Records the result on the
    /// Active key; returns how many clients are still behind.
    /// </summary>
    public async Task<int> CheckAllAsync(DateTime now, CancellationToken cancellationToken = default)
    {
        if (_publisher is null)
        {
            return 0;
        }

        var published = await _keys.ListPublishedAsync(ClientKeyPurpose.KeycloakClients, cancellationToken);
        if (published.Count == 0)
        {
            return 0;
        }

        var kids = published.Select(k => k.Kid).ToHashSet(StringComparer.Ordinal);
        var behind = await SyncAsync(published, state => state.Kids.SetEquals(kids), cancellationToken);
        await RecordAsync(published.FirstOrDefault(k => k.Status == ClientKeyStatus.Active), now, behind, cancellationToken);
        return behind;
    }

    /// <summary>
    /// Creates a key for <paramref name="purpose"/> with the provider and algorithm settings, saved with
    /// <paramref name="status"/> (New, or Active for a purpose with none). Null when the settings name nothing
    /// usable, or another instance saved one first (the caller carries on with that one).
    /// </summary>
    internal async Task<StoredClientKeyDto?> CreateAsync(ClientKeyPurpose purpose, ClientKeyStatus status, DateTime now, CancellationToken cancellationToken)
    {
        var providerName = await GetStringAsync(ClientKeySettingKeys.Provider, ClientKeySettingKeys.ProviderDefault, cancellationToken);
        var algorithm = await GetStringAsync(ClientKeySettingKeys.Algorithm, ClientKeySettingKeys.AlgorithmDefault, cancellationToken);
        if (!_providers.TryGetValue(providerName, out var provider))
        {
            _logger.LogWarning("No client key provider named {Provider} is registered; the key in use stays in use", providerName);
            return null;
        }

        if (!ClientKeyAlgorithms.IsSupported(algorithm))
        {
            _logger.LogWarning("Client key algorithm {Algorithm} is not supported; the key in use stays in use", algorithm);
            return null;
        }

        var created = await provider.CreateAsync(algorithm, cancellationToken);
        return await SaveAsync(purpose, status, provider.Name, created, algorithm, ClientKeyOrigin.Generated, now, cancellationToken);
    }

    /// <summary>Saves a key a provider created or imported, with a new <c>kid</c> and its rotation date.</summary>
    internal async Task<StoredClientKeyDto?> SaveAsync(
        ClientKeyPurpose purpose, ClientKeyStatus status, string providerName, ProviderKey created, string algorithm,
        ClientKeyOrigin origin, DateTime now, CancellationToken cancellationToken)
    {
        var kid = ClientKeyMaterial.NewKid();
        var jwk = created.PublicJwk with { Kid = kid, Alg = algorithm };
        var rotationDays = Math.Clamp(
            await GetIntAsync(ClientKeySettingKeys.RotationDays, ClientKeySettingKeys.RotationDaysDefault, cancellationToken),
            ClientKeySettingKeys.RotationDaysMin, ClientKeySettingKeys.RotationDaysMax);
        var result = await _keys.AddAsync(new StoredClientKeyDto
        {
            Kid = kid,
            Purpose = purpose,
            Provider = providerName,
            ProviderReference = created.ProviderReference,
            Algorithm = algorithm,
            PublicJwk = JsonSerializer.Serialize(jwk),
            Thumbprint = ClientKeyMaterial.Thumbprint(jwk),
            Status = status,
            Origin = origin,
            RotationDueAt = now.AddDays(rotationDays),
            ActivatedAt = status == ClientKeyStatus.Active ? now : null
        }, cancellationToken);

        if (!result.Success)
        {
            // Another instance saved a key with this status first: forget ours
            await _providers[providerName].EraseAsync(created.ProviderReference, origin, cancellationToken);
            return null;
        }

        _logger.LogInformation("Client key {Kid} ({Algorithm}, {Provider}) created for {Purpose} as {Status}", kid, algorithm, providerName, purpose, status);
        return result.Data;
    }

    private async Task<ClientKeyRotationStep> RetireDueAsync(
        IReadOnlyList<StoredClientKeyDto> published, DateTime now, bool immediately, CancellationToken cancellationToken)
    {
        var due = DueRetiring(published, now, immediately);
        if (due.Count == 0)
        {
            return ClientKeyRotationStep.None;
        }

        // (d)
        if (_publisher is null)
        {
            return ClientKeyRotationStep.Blocked;
        }

        var remaining = published.Where(k => !due.Contains(k)).ToList();
        var dueKids = due.Select(k => k.Kid).ToHashSet(StringComparer.Ordinal);
        var behind = await SyncAsync(remaining, state => !state.Kids.Overlaps(dueKids), cancellationToken);
        if (behind > 0)
        {
            _logger.LogWarning("Client keys {Kids}: {Behind} clients still carry them; retrying at the next run", string.Join(", ", dueKids), behind);
            return ClientKeyRotationStep.RetirePending;
        }

        foreach (var key in due)
        {
            if (await _keys.RetireAsync(key.Id, now, cancellationToken))
            {
                await EraseFromProviderAsync(key, cancellationToken);
                _logger.LogInformation("Client key {Kid} removed from every client and Retired", key.Kid);
            }
        }

        if (immediately)
        {
            _logger.LogWarning("Client keys {Kids} were removed without the grace period; a sign-in in flight on another instance may fail once", string.Join(", ", dueKids));
        }

        return ClientKeyRotationStep.Retired;
    }

    private async Task<ClientKeyRotationStep> EraseDueAsync(
        IReadOnlyList<StoredClientKeyDto> published, DateTime now, bool immediately, CancellationToken cancellationToken)
    {
        var erased = false;
        foreach (var key in DueRetiring(published, now, immediately).Where(k => k.ProviderReference is not null))
        {
            if (await _keys.EraseAsync(key.Id, cancellationToken))
            {
                await EraseFromProviderAsync(key, cancellationToken);
                _logger.LogInformation("Provisioning client key {Kid} erased; it stays on the client until the Keycloak clients are next repaired (POST /api/system/client-keys/repair)", key.Kid);
                erased = true;
            }
        }

        return erased ? ClientKeyRotationStep.Erased : ClientKeyRotationStep.None;
    }

    private List<StoredClientKeyDto> DueRetiring(IReadOnlyList<StoredClientKeyDto> published, DateTime now, bool immediately)
    {
        var grace = TimeSpan.FromMinutes(Math.Max(1, _options.CurrentValue.ClientKeyRetiringGraceMinutes));
        return published
            .Where(k => k.Status == ClientKeyStatus.Retiring && (immediately || k.RetiringAt is null || now - k.RetiringAt.Value >= grace))
            .ToList();
    }

    /// <summary>
    /// Gives every target the keys in <paramref name="keys"/> when it does not satisfy <paramref name="isCurrent"/>
    /// already, then reads it back. Returns how many targets are still not current. A target whose realm does not
    /// exist is skipped (G12); one whose client does not exist yet counts as behind.
    /// </summary>
    private async Task<int> SyncAsync(
        IReadOnlyList<StoredClientKeyDto> keys, Func<ClientKeyTargetState, bool> isCurrent, CancellationToken cancellationToken)
    {
        var jwks = keys.Select(k => JsonSerializer.Deserialize<JsonWebKeyDto>(k.PublicJwk)!).ToList();
        var realms = await _organizations.ListRealmNamesAsync(cancellationToken);
        var targets = await _publisher!.ListTargetsAsync(realms, cancellationToken);
        var behind = 0;
        using var slots = new SemaphoreSlim(Math.Max(1, _options.CurrentValue.ClientKeyPublishConcurrency));

        await Task.WhenAll(targets.Select(async target =>
        {
            await slots.WaitAsync(cancellationToken);
            try
            {
                if (!await SyncTargetAsync(target, jwks, isCurrent, cancellationToken))
                {
                    Interlocked.Increment(ref behind);
                }
            }
            finally
            {
                slots.Release();
            }
        }));

        return behind;
    }

    private async Task<bool> SyncTargetAsync(
        ClientKeyTarget target, IReadOnlyList<JsonWebKeyDto> jwks, Func<ClientKeyTargetState, bool> isCurrent, CancellationToken cancellationToken)
    {
        var before = await _publisher!.ReadAsync(target, cancellationToken);
        if (!before.Success)
        {
            _logger.LogWarning("Client {ClientId} in realm {Realm} could not be read: {Reason}", target.ClientId, target.Realm, before.Message);
            return false;
        }

        switch (before.Data!.Presence)
        {
            case ClientKeyTargetPresence.RealmMissing when target.IsEnterpriseRealm:
                _logger.LogWarning("Realm {Realm} does not exist; its keys are skipped", target.Realm);
                return true;
            case ClientKeyTargetPresence.RealmMissing:
            case ClientKeyTargetPresence.ClientMissing:
                return false;
        }

        if (isCurrent(before.Data))
        {
            return true;
        }

        var written = await _publisher.PublishAsync(target, jwks, cancellationToken);
        if (!written.Success)
        {
            _logger.LogWarning("Client {ClientId} in realm {Realm} could not be updated: {Reason}", target.ClientId, target.Realm, written.Message);
            return false;
        }

        // Read back: a slower write of an older set by another instance must not count as done (§6.4)
        var after = await _publisher.ReadAsync(target, cancellationToken);
        return after.Success && after.Data!.Presence == ClientKeyTargetPresence.Present && isCurrent(after.Data);
    }

    private async Task RecordAsync(StoredClientKeyDto? active, DateTime now, int behind, CancellationToken cancellationToken)
    {
        if (active is not null)
        {
            await _keys.RecordVerificationAsync(active.Id, now, behind, cancellationToken);
        }
    }

    private async Task EraseFromProviderAsync(StoredClientKeyDto key, CancellationToken cancellationToken)
    {
        if (key.ProviderReference is not null && _providers.TryGetValue(key.Provider, out var provider))
        {
            await provider.EraseAsync(key.ProviderReference, key.Origin, cancellationToken);
        }
    }

    private async Task<string> GetStringAsync(string key, string fallback, CancellationToken cancellationToken)
    {
        var result = await _settings.GetAsync<string>(key, cancellationToken);
        return result.Success && !string.IsNullOrWhiteSpace(result.Data) ? result.Data.Trim() : fallback;
    }

    private async Task<int> GetIntAsync(string key, int fallback, CancellationToken cancellationToken)
    {
        var result = await _settings.GetAsync<int>(key, cancellationToken);
        return result.Success && result.Data > 0 ? result.Data : fallback;
    }
}
