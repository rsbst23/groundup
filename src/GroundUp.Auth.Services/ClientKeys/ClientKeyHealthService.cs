using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Abstractions;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Services.ClientKeys;

/// <summary>
/// Default implementation of <see cref="IClientKeyHealthService"/>: no Active key is Unhealthy; a rotation stuck on a
/// step, clients behind at the last check, or a key that needs a person near its date is Degraded.
/// </summary>
internal sealed class ClientKeyHealthService : IClientKeyHealthService
{
    private readonly IClientKeyRepository _keys;
    private readonly ISettingsService _settings;
    private readonly IOptionsMonitor<AuthOptions> _authOptions;
    private readonly IOptionsMonitor<KeycloakOptions> _keycloakOptions;
    private readonly IClientKeyPublisher? _publisher;

    /// <summary>
    /// Initializes a new instance of <see cref="ClientKeyHealthService"/>. Without an identity provider package
    /// (<paramref name="publisher"/> null) there are no clients to sign in to, and the keys are always healthy.
    /// </summary>
    public ClientKeyHealthService(
        IClientKeyRepository keys,
        ISettingsService settings,
        IOptionsMonitor<AuthOptions> authOptions,
        IOptionsMonitor<KeycloakOptions> keycloakOptions,
        IClientKeyPublisher? publisher = null)
    {
        _keys = keys;
        _settings = settings;
        _authOptions = authOptions;
        _keycloakOptions = keycloakOptions;
        _publisher = publisher;
    }

    /// <inheritdoc />
    public async Task<ClientKeyHealthDto> EvaluateAsync(CancellationToken cancellationToken = default)
    {
        if (_publisher is not { IsConfigured: true })
        {
            // Before keycloak-bootstrap nothing signs in to the identity provider yet (G1)
            return new ClientKeyHealthDto(ClientKeyHealthStatus.Healthy, "The identity provider is not set up yet; no sign-in key is needed.", Empty);
        }

        var now = DateTime.UtcNow;
        var keys = await _keys.ListAsync(cancellationToken);
        var active = keys.FirstOrDefault(k => k.Purpose == ClientKeyPurpose.KeycloakClients && k.Status == ClientKeyStatus.Active);
        if (active is null)
        {
            return new ClientKeyHealthDto(
                ClientKeyHealthStatus.Unhealthy,
                "There is no Active sign-in key, so no sign-in to the identity provider works: repair the Keycloak clients with a master admin's sign-in (POST /api/system/client-keys/repair).",
                Empty);
        }

        var options = _authOptions.CurrentValue;
        var stuck = TimeSpan.FromMinutes(Math.Max(1, options.ClientKeyRotationStuckMinutes));
        var grace = TimeSpan.FromMinutes(Math.Max(1, options.ClientKeyRetiringGraceMinutes));
        var warningDays = await ClientKeyDueDates.WarningDaysAsync(_settings, cancellationToken);
        var problems = new List<string>();
        var data = new Dictionary<string, object>
        {
            ["activeKid"] = active.Kid,
            ["algorithm"] = active.Algorithm,
            ["rotationDueAt"] = active.RotationDueAt
        };
        if (active.LastVerifiedAt is { } verifiedAt)
        {
            data["lastVerifiedAt"] = verifiedAt;
            data["targetsBehind"] = active.TargetsBehind ?? 0;
        }

        if (keys.FirstOrDefault(k => k.Purpose == ClientKeyPurpose.KeycloakClients && k.Status == ClientKeyStatus.New) is { } fresh)
        {
            data["newKid"] = fresh.Kid;
            if (now - fresh.CreatedAt >= stuck)
            {
                problems.Add($"A rotation has been waiting since {fresh.CreatedAt:u} for the new key {fresh.Kid} to reach every client.");
            }
        }

        foreach (var retiring in keys.Where(k => k.Purpose == ClientKeyPurpose.KeycloakClients && k.Status == ClientKeyStatus.Retiring
                     && k.RetiringAt is { } at && now - at >= grace + stuck))
        {
            problems.Add($"The replaced key {retiring.Kid} is still on a client long after its grace period.");
        }

        if (active.TargetsBehind is > 0)
        {
            var clients = active.TargetsBehind == 1 ? "1 client" : $"{active.TargetsBehind} clients";
            problems.Add($"{clients} did not carry the current keys at the last check ({active.LastVerifiedAt:u}); "
                + "if this stays, repair the Keycloak clients with a master admin's sign-in (POST /api/system/client-keys/repair).");
        }

        if (ClientKeyDueDates.NeedsReplacement(active, now, warningDays))
        {
            problems.Add($"The imported key {active.Kid} is due on {active.RotationDueAt:yyyy-MM-dd}: import its replacement, or use Rotate now.");
        }

        if (!string.IsNullOrWhiteSpace(_keycloakOptions.CurrentValue.ProvisioningClientId))
        {
            var provisioning = keys.FirstOrDefault(k => k.Purpose == ClientKeyPurpose.Provisioning && k.Status == ClientKeyStatus.Active);
            if (provisioning is null)
            {
                problems.Add("The provisioning client has no Active key, so enterprise organizations cannot be created: repair the Keycloak clients with a master admin's sign-in (POST /api/system/client-keys/repair).");
            }
            else if (ClientKeyDueDates.NeedsReplacement(provisioning, now, warningDays))
            {
                data["provisioningKid"] = provisioning.Kid;
                problems.Add($"The provisioning client's key {provisioning.Kid} is due on {provisioning.RotationDueAt:yyyy-MM-dd}: "
                    + "give it a new key by repairing the Keycloak clients with replaceProvisioningKey (POST /api/system/client-keys/repair).");
            }
        }

        return problems.Count == 0
            ? new ClientKeyHealthDto(ClientKeyHealthStatus.Healthy, $"Sign-in key {active.Kid} ({active.Algorithm}) is Active.", data)
            : new ClientKeyHealthDto(ClientKeyHealthStatus.Degraded, string.Join(" ", problems), data);
    }

    private static readonly IReadOnlyDictionary<string, object> Empty = new Dictionary<string, object>();
}
