using System.Security.Cryptography;
using System.Text.Json;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Services.Setup.Keycloak;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.ClientKeys;

/// <summary>
/// Default implementation of <see cref="IClientKeyAdministrationService"/> (GU-143 design §6.6, §7, §8). Rotate now and
/// import run the rotation's steps inline through <see cref="ClientKeyRotator"/>, the same steps the background run
/// takes, so several instances stay safe (§6.4). Only the Keycloak clients' key is managed here; the provisioning
/// client's key is replaced by the setup step <c>keycloak-bootstrap</c> (D10).
/// </summary>
internal sealed class ClientKeyAdministrationService : IClientKeyAdministrationService
{
    /// <summary>How long Rotate now and import wait for the steps before leaving them to the background run.</summary>
    internal static readonly TimeSpan InlineLimit = TimeSpan.FromSeconds(60);

    private const ClientKeyPurpose Purpose = ClientKeyPurpose.KeycloakClients;

    private readonly ICurrentUser _currentUser;
    private readonly IPermissionService _permissions;
    private readonly IClientKeyRepository _keys;
    private readonly ClientKeyRotator _rotator;
    private readonly IClientAssertionSigner _signer;
    private readonly ISettingsService _settings;
    private readonly IReadOnlyDictionary<string, IClientKeyProvider> _providers;
    private readonly IClientKeyPublisher? _publisher;
    private readonly KeycloakClientsConfigurator? _configurator;
    private readonly ILogger<ClientKeyAdministrationService> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="ClientKeyAdministrationService"/>. <paramref name="publisher"/> is null
    /// without an identity provider package; then rotating and importing are refused. <paramref name="configurator"/> is
    /// null without the setup module (<c>AddGroundUpBootstrap</c>); then repairing is refused.
    /// </summary>
    public ClientKeyAdministrationService(
        ICurrentUser currentUser,
        IPermissionService permissions,
        IClientKeyRepository keys,
        ClientKeyRotator rotator,
        IClientAssertionSigner signer,
        ISettingsService settings,
        IEnumerable<IClientKeyProvider> providers,
        ILogger<ClientKeyAdministrationService> logger,
        IClientKeyPublisher? publisher = null,
        KeycloakClientsConfigurator? configurator = null)
    {
        _configurator = configurator;
        _currentUser = currentUser;
        _permissions = permissions;
        _keys = keys;
        _rotator = rotator;
        _signer = signer;
        _settings = settings;
        _providers = providers.ToDictionary(p => p.Name, StringComparer.Ordinal);
        _logger = logger;
        _publisher = publisher;
    }

    /// <inheritdoc />
    public async Task<OperationResult<ClientKeysOverviewDto>> GetOverviewAsync(CancellationToken cancellationToken = default)
    {
        var admin = await RequireSystemAdminAsync(cancellationToken);
        if (!admin.Success)
        {
            return admin.AsFailure<ClientKeysOverviewDto>();
        }

        _logger.LogInformation("Client keys listed by {CallerId}", _currentUser.UserId);
        return OperationResult<ClientKeysOverviewDto>.Ok(await OverviewAsync(cancellationToken));
    }

    /// <inheritdoc />
    public async Task<OperationResult<ClientKeysOverviewDto>> RotateAsync(bool immediately, CancellationToken cancellationToken = default)
    {
        var ready = await RequireReadyAsync(cancellationToken);
        if (!ready.Success)
        {
            return ready.AsFailure<ClientKeysOverviewDto>();
        }

        var old = await _keys.GetActiveAsync(Purpose, cancellationToken);
        var first = await _rotator.AdvanceAsync(Purpose, DateTime.UtcNow, startRotation: true, immediately: immediately, cancellationToken: cancellationToken);
        if (first is not (ClientKeyRotationStep.NewKeyCreated or ClientKeyRotationStep.FirstKeyCreated))
        {
            return OperationResult<ClientKeysOverviewDto>.Fail(
                $"A new key could not be created: check the settings {ClientKeySettingKeys.Provider} and {ClientKeySettingKeys.Algorithm}.",
                503, AuthErrorCodes.ClientKeyUnavailable);
        }

        var fresh = await _keys.GetNewAsync(Purpose, cancellationToken) ?? await _keys.GetActiveAsync(Purpose, cancellationToken);
        _logger.LogInformation(
            "Client key rotation started by {CallerId}: {OldKid} to be replaced by {NewKid}, immediately {Immediately}",
            _currentUser.UserId, old?.Kid, fresh?.Kid, immediately);

        if (first == ClientKeyRotationStep.FirstKeyCreated)
        {
            // There was no key at all (a reset table): the first one is Active at once, so publish it now
            await _rotator.CheckAllAsync(DateTime.UtcNow, cancellationToken);
            _signer.Invalidate(Purpose);
        }
        else
        {
            await CompleteAsync(immediately, cancellationToken);
        }

        return OperationResult<ClientKeysOverviewDto>.Ok(await OverviewAsync(cancellationToken));
    }

    /// <inheritdoc />
    public async Task<OperationResult<ClientKeysOverviewDto>> ImportAsync(string? privateKeyPem, CancellationToken cancellationToken = default)
    {
        var ready = await RequireReadyAsync(cancellationToken);
        if (!ready.Success)
        {
            return ready.AsFailure<ClientKeysOverviewDto>();
        }

        var parsed = ClientKeyMaterial.ParsePem(privateKeyPem);
        if (!parsed.Success)
        {
            _logger.LogInformation("Client key import by {CallerId} refused: {Reason}", _currentUser.UserId, parsed.Message);
            return parsed.AsFailure<ClientKeysOverviewDto>();
        }

        var pkcs8 = parsed.Data!.Pkcs8;
        var algorithm = parsed.Data.Algorithm;
        try
        {
            // G8: the same key twice, or the Active key again, would make the rotation a no-op that looks like one
            string thumbprint;
            using (var key = ClientKeyMaterial.Load(pkcs8, algorithm))
            {
                thumbprint = ClientKeyMaterial.Thumbprint(ClientKeyMaterial.PublicJwk(key, algorithm));
            }

            if ((await _keys.ListAsync(cancellationToken)).Any(k => k.Status != ClientKeyStatus.Retired && k.Thumbprint == thumbprint))
            {
                return Invalid("This key is already in use; import a different key.");
            }

            var providerName = await ProviderNameAsync(cancellationToken);
            if (!_providers.TryGetValue(providerName, out var provider))
            {
                return OperationResult<ClientKeysOverviewDto>.Fail(
                    $"No client key provider named '{providerName}' is registered; check the setting {ClientKeySettingKeys.Provider}.",
                    503, AuthErrorCodes.ClientKeyUnavailable);
            }

            var stored = await provider.ImportAsync(pkcs8, algorithm, cancellationToken);
            var saved = await _rotator.SaveAsync(
                Purpose, ClientKeyStatus.New, provider.Name, stored, algorithm, ClientKeyOrigin.Imported, DateTime.UtcNow, cancellationToken);
            if (saved is null)
            {
                // Another instance started a rotation a moment ago (the unique index keeps one New key)
                return InProgress((await _keys.GetNewAsync(Purpose, cancellationToken))?.Kid);
            }

            _logger.LogInformation("Client key {Kid} ({Algorithm}) imported by {CallerId}", saved.Kid, algorithm, _currentUser.UserId);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pkcs8);
        }

        await CompleteAsync(immediately: false, cancellationToken);
        return OperationResult<ClientKeysOverviewDto>.Ok(await OverviewAsync(cancellationToken));
    }

    /// <inheritdoc />
    public async Task<OperationResult<ClientKeysOverviewDto>> RepairAsync(RepairClientKeysDto request, CancellationToken cancellationToken = default)
    {
        var admin = await RequireSystemAdminAsync(cancellationToken);
        if (!admin.Success)
        {
            return admin.AsFailure<ClientKeysOverviewDto>();
        }

        if (_configurator is null || _publisher is null)
        {
            return OperationResult<ClientKeysOverviewDto>.Fail(
                "Repairing the Keycloak clients needs the setup module and the Keycloak package (AddGroundUpBootstrap, AddGroundUpAuthKeycloak).",
                409, ErrorCodes.Conflict);
        }

        var username = request.MasterAdminUsername?.Trim();
        var password = request.MasterAdminPassword;
        if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
        {
            return OperationResult<ClientKeysOverviewDto>.BadRequest("A Keycloak master admin's username and password are required.");
        }

        if (request.Immediately && !request.ReplaceProvisioningKey)
        {
            return OperationResult<ClientKeysOverviewDto>.BadRequest("Remove the old provisioning key at once only together with replacing it.");
        }

        var configured = await _configurator.ConfigureAsync(username, password, request.ReplaceProvisioningKey, request.Immediately, cancellationToken);
        if (!configured.Success)
        {
            _logger.LogWarning("Keycloak client repair by {CallerId} failed: {Reason}", _currentUser.UserId, configured.Message);
            // The configurator speaks the setup wizard's codes (keycloak_credentials_rejected); this API uses the API's
            return OperationResult<ClientKeysOverviewDto>.Fail(configured.Message, configured.StatusCode, ApiErrorCode(configured.ErrorCode));
        }

        // Every client, enterprise realms included, now that the API can sign in again; the health check reads the result
        var behind = await _rotator.CheckAllAsync(DateTime.UtcNow, cancellationToken);
        _logger.LogInformation(
            "Keycloak clients repaired by {CallerId}: provisioning key replaced {Replaced}, immediately {Immediately}; {Behind} clients still behind",
            _currentUser.UserId, request.ReplaceProvisioningKey, request.Immediately, behind);
        return OperationResult<ClientKeysOverviewDto>.Ok(await OverviewAsync(cancellationToken));
    }

    /// <summary>
    /// Takes the New key through publishing (b) and activation (c), and with <paramref name="immediately"/> removes the
    /// old key (d), for at most <see cref="InlineLimit"/>. A step that cannot finish (a client not reachable) is left to
    /// the background run, which retries it.
    /// </summary>
    private async Task CompleteAsync(bool immediately, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(InlineLimit);
        try
        {
            for (var step = 0; step < 4; step++)
            {
                var done = await _rotator.AdvanceAsync(Purpose, DateTime.UtcNow, immediately: immediately, cancellationToken: limit.Token);
                if (done == ClientKeyRotationStep.Activated)
                {
                    // This instance signs with the new key at once; the others within ClientKeyReloadSeconds
                    _signer.Invalidate(Purpose);
                    if (!immediately)
                    {
                        return;
                    }
                }
                else if (done is not ClientKeyRotationStep.Published)
                {
                    if (done is ClientKeyRotationStep.PublishPending or ClientKeyRotationStep.RetirePending or ClientKeyRotationStep.Blocked)
                    {
                        _logger.LogInformation("Client key rotation is waiting at {Step}; the background run continues it", done);
                    }

                    return;
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation("Client key rotation took longer than {Seconds} seconds; the background run continues it", InlineLimit.TotalSeconds);
        }
    }

    private async Task<ClientKeysOverviewDto> OverviewAsync(CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var warningDays = await ClientKeyDueDates.WarningDaysAsync(_settings, cancellationToken);
        var keys = (await _keys.ListAsync(cancellationToken)).OrderByDescending(k => k.CreatedAt).ToList();
        var active = keys.FirstOrDefault(k => k.Purpose == Purpose && k.Status == ClientKeyStatus.Active);

        return new ClientKeysOverviewDto(
            keys.Select(k => new ClientKeyDto(
                k.Kid, k.Purpose, k.Provider, k.Algorithm, k.Status, k.Origin, k.CreatedAt, k.ActivatedAt, k.RetiringAt, k.RetiredAt,
                k.RotationDueAt,
                ClientKeyDueDates.NeedsReplacement(k, now, warningDays),
                k.ProviderReference is null,
                JsonSerializer.Deserialize<JsonWebKeyDto>(k.PublicJwk)!)).ToList(),
            keys.Any(k => k.Purpose == Purpose && k.Status == ClientKeyStatus.New),
            active?.LastVerifiedAt,
            active?.TargetsBehind,
            warningDays);
    }

    /// <summary>A System Admin, the identity provider set up, and no rotation in progress.</summary>
    private async Task<OperationResult> RequireReadyAsync(CancellationToken cancellationToken)
    {
        var admin = await RequireSystemAdminAsync(cancellationToken);
        if (!admin.Success)
        {
            return admin;
        }

        if (_publisher is not { IsConfigured: true })
        {
            return OperationResult.Fail(
                "The identity provider is not set up yet: run the setup step keycloak-bootstrap first.", 409, ErrorCodes.Conflict);
        }

        return await _keys.GetNewAsync(Purpose, cancellationToken) is { } fresh
            ? InProgress(fresh.Kid).AsFailure()
            : OperationResult.Ok();
    }

    private async Task<OperationResult> RequireSystemAdminAsync(CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        if (userId == Guid.Empty)
        {
            return OperationResult.Unauthorized();
        }

        if (await _permissions.IsSystemAdminAsync(userId, cancellationToken))
        {
            return OperationResult.Ok();
        }

        _logger.LogInformation("Client key administration refused for {CallerId}: not a System Admin", userId);
        return OperationResult.Fail("Only a System Admin can manage the sign-in keys.", 403, AuthErrorCodes.SystemAdminRequired);
    }

    /// <summary>A setup wizard error code as the API's: a Keycloak failure is <c>IDP_ERROR</c>, the others upper case.</summary>
    internal static string? ApiErrorCode(string? setupCode) => setupCode switch
    {
        null => null,
        "keycloak_error" => AuthErrorCodes.IdpError,
        _ => setupCode.ToUpperInvariant()
    };

    private async Task<string> ProviderNameAsync(CancellationToken cancellationToken)
    {
        var result = await _settings.GetAsync<string>(ClientKeySettingKeys.Provider, cancellationToken);
        return result.Success && !string.IsNullOrWhiteSpace(result.Data) ? result.Data.Trim() : ClientKeySettingKeys.ProviderDefault;
    }

    private static OperationResult<ClientKeysOverviewDto> InProgress(string? kid) => OperationResult<ClientKeysOverviewDto>.Fail(
        $"A rotation is already in progress (new key {kid}); try again once it is Active.", 409, ErrorCodes.Conflict);

    private static OperationResult<ClientKeysOverviewDto> Invalid(string message)
        => OperationResult<ClientKeysOverviewDto>.Fail(message, 400, AuthErrorCodes.ClientKeyInvalid);
}
