using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Keycloak;

/// <summary>
/// Keycloak implementation of <see cref="IIdentityProviderProvisioner"/> (GU-69). Realm and client calls use the
/// provisioning client's token (<see cref="ProvisioningTokenCache"/>); reading the shared realm's SMTP settings uses
/// the shared realm's admin token, which may read its own realm. Every default is set here, in one place.
/// </summary>
internal sealed partial class KeycloakIdentityProviderProvisioner : IIdentityProviderProvisioner
{
    /// <summary>How long Keycloak keeps a realm's login and admin events: 90 days.</summary>
    internal const int EventsExpirationSeconds = 90 * 24 * 60 * 60;

    /// <summary>Passwords a person may not reuse.</summary>
    internal const int PasswordHistory = 5;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<KeycloakOptions> _options;
    private readonly ProvisioningTokenCache _provisioningToken;
    private readonly AdminTokenCache _sharedAdminToken;
    private readonly ILogger<KeycloakIdentityProviderProvisioner> _logger;
    private readonly IOptions<AuthOptions> _authOptions;

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public KeycloakIdentityProviderProvisioner(
        IHttpClientFactory httpClientFactory,
        IOptionsMonitor<KeycloakOptions> options,
        ProvisioningTokenCache provisioningToken,
        AdminTokenCache sharedAdminToken,
        ILogger<KeycloakIdentityProviderProvisioner> logger,
        IOptions<AuthOptions> authOptions)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _provisioningToken = provisioningToken;
        _sharedAdminToken = sharedAdminToken;
        _logger = logger;
        _authOptions = authOptions;
    }

    /// <inheritdoc />
    public bool IsConfigured
    {
        get
        {
            var o = _options.CurrentValue;
            // GU-143: no secret; its token is signed with the provisioning key, and a call without one fails clearly
            return !string.IsNullOrWhiteSpace(o.ProvisioningClientId);
        }
    }

    /// <inheritdoc />
    public async Task<OperationResult> CreateRealmAsync(EnterpriseRealmSpec spec, CancellationToken cancellationToken = default)
    {
        if (Refuse(spec.RealmName) is { } refused)
        {
            return refused;
        }

        var realm = BuildRealm(spec, await ReadSharedSmtpAsync(cancellationToken), _authOptions.Value.EnterpriseLoginTheme);
        var response = await SendAsync(HttpMethod.Post, "admin/realms", realm, cancellationToken);
        if (response.Failure is { } failure)
        {
            return failure;
        }

        // Keycloak gives the provisioning client this realm's admin roles; only a new token carries them (R1)
        _provisioningToken.Invalidate();

        if (response.Status == HttpStatusCode.Conflict)
        {
            // The name is unique to its organization: a conflict means a retried request already created it (G4)
            var exists = await RealmExistsAsync(spec.RealmName, cancellationToken);
            if (exists is not { Success: true, Data: true })
            {
                return Error("create the realm", spec.RealmName, response.Status);
            }

            _logger.LogInformation("Realm {RealmName} already existed; created by an earlier attempt", spec.RealmName);
        }
        else if (response.Status != HttpStatusCode.Created)
        {
            return Error("create the realm", spec.RealmName, response.Status);
        }

        _logger.LogInformation("Realm {RealmName} created", spec.RealmName);
        return OperationResult.Ok();
    }

    /// <inheritdoc />
    public async Task<OperationResult> CreateAppClientAsync(string realmName, AppClientSpec spec, CancellationToken cancellationToken = default)
    {
        if (Refuse(realmName) is { } refused)
        {
            return refused;
        }

        var response = await SendAsync(HttpMethod.Post, $"admin/realms/{realmName}/clients", BuildAppClient(spec), cancellationToken);
        if (response.Failure is { } failure)
        {
            return failure;
        }

        if (response.Status == HttpStatusCode.Conflict)
        {
            var existing = await SendAsync(
                HttpMethod.Get, $"admin/realms/{realmName}/clients?clientId={Uri.EscapeDataString(spec.ClientId)}", null, cancellationToken);
            if (existing.Failure is not null || existing.Body is not JsonArray { Count: > 0 })
            {
                return Error("create the app client", realmName, response.Status);
            }
        }
        else if (response.Status != HttpStatusCode.Created)
        {
            return Error("create the app client", realmName, response.Status);
        }

        _logger.LogInformation("Realm {RealmName}: app client {ClientId} created", realmName, spec.ClientId);
        return OperationResult.Ok();
    }

    /// <inheritdoc />
    public async Task<OperationResult<EnterpriseRealmSettings>> GetRealmSettingsAsync(string realmName, CancellationToken cancellationToken = default)
    {
        if (Refuse(realmName) is { } refused)
        {
            return refused.AsFailure<EnterpriseRealmSettings>();
        }

        var response = await SendAsync(HttpMethod.Get, $"admin/realms/{realmName}", null, cancellationToken);
        if (response.Failure is { } failure)
        {
            return failure.AsFailure<EnterpriseRealmSettings>();
        }

        if (response.Status == HttpStatusCode.NotFound)
        {
            return OperationResult<EnterpriseRealmSettings>.NotFound($"Realm '{realmName}' not found");
        }

        if (response.Status != HttpStatusCode.OK || response.Body is not JsonObject realm)
        {
            return Error("read the realm", realmName, response.Status).AsFailure<EnterpriseRealmSettings>();
        }

        var lengthMatch = LengthPolicy().Match(realm["passwordPolicy"]?.GetValue<string>() ?? string.Empty);
        return OperationResult<EnterpriseRealmSettings>.Ok(new EnterpriseRealmSettings(
            lengthMatch.Success ? int.Parse(lengthMatch.Groups[1].Value, CultureInfo.InvariantCulture) : 0,
            new RealmSessionSpec(
                realm["ssoSessionIdleTimeout"]?.GetValue<int>() ?? 0,
                realm["ssoSessionMaxLifespan"]?.GetValue<int>() ?? 0,
                realm["accessTokenLifespan"]?.GetValue<int>() ?? 0)));
    }

    /// <inheritdoc />
    public async Task<OperationResult> UpdateRealmSettingsAsync(string realmName, EnterpriseRealmSettings settings, CancellationToken cancellationToken = default)
    {
        if (Refuse(realmName) is { } refused)
        {
            return refused;
        }

        // Keycloak updates the fields a representation carries and leaves the others
        var update = new JsonObject();
        ApplySettings(update, settings);
        var response = await SendAsync(HttpMethod.Put, $"admin/realms/{realmName}", update, cancellationToken);
        if (response.Failure is { } failure)
        {
            return failure;
        }

        if (response.Status == HttpStatusCode.NotFound)
        {
            return OperationResult.NotFound($"Realm '{realmName}' not found");
        }

        return response.Status == HttpStatusCode.NoContent
            ? OperationResult.Ok()
            : Error("update the realm", realmName, response.Status);
    }

    /// <inheritdoc />
    public async Task<OperationResult> SetRegistrationAllowedAsync(string realmName, bool allowed, CancellationToken cancellationToken = default)
    {
        if (Refuse(realmName) is { } refused)
        {
            return refused;
        }

        // A partial update: Keycloak changes only registrationAllowed
        var update = new JsonObject { ["registrationAllowed"] = allowed };
        var response = await SendAsync(HttpMethod.Put, $"admin/realms/{realmName}", update, cancellationToken);
        if (response.Failure is { } failure)
        {
            return failure;
        }

        if (response.Status == HttpStatusCode.NotFound)
        {
            return OperationResult.NotFound($"Realm '{realmName}' not found");
        }

        return response.Status == HttpStatusCode.NoContent
            ? OperationResult.Ok()
            : Error("update the realm's registration", realmName, response.Status);
    }

    /// <inheritdoc />
    public async Task<OperationResult<bool>> RealmExistsAsync(string realmName, CancellationToken cancellationToken = default)
    {
        if (Refuse(realmName) is { } refused)
        {
            return refused.AsFailure<bool>();
        }

        var response = await SendAsync(HttpMethod.Get, $"admin/realms/{realmName}", null, cancellationToken);
        if (response.Failure is { } failure)
        {
            return failure.AsFailure<bool>();
        }

        return response.Status switch
        {
            HttpStatusCode.OK => OperationResult<bool>.Ok(true),
            HttpStatusCode.NotFound => OperationResult<bool>.Ok(false),
            // The provisioning client may only see realms it created: one it may not read is not one of its own
            HttpStatusCode.Forbidden => OperationResult<bool>.Ok(false),
            _ => Error("read the realm", realmName, response.Status).AsFailure<bool>()
        };
    }

    /// <inheritdoc />
    public async Task<OperationResult> DeleteRealmAsync(string realmName, CancellationToken cancellationToken = default)
    {
        if (Refuse(realmName) is { } refused)
        {
            return refused;
        }

        var response = await SendAsync(HttpMethod.Delete, $"admin/realms/{realmName}", null, cancellationToken);
        if (response.Failure is { } failure)
        {
            return failure;
        }

        if (response.Status is HttpStatusCode.NoContent or HttpStatusCode.NotFound)
        {
            _logger.LogInformation("Realm {RealmName} deleted", realmName);
            return OperationResult.Ok();
        }

        return Error("delete the realm", realmName, response.Status);
    }

    /// <summary>
    /// The realm representation: GroundUp's secure defaults (design §5) and the spec, with <paramref name="loginTheme"/>
    /// as its login theme when one is given (GU-167; none: Keycloak's own).
    /// </summary>
    internal static JsonObject BuildRealm(EnterpriseRealmSpec spec, JsonObject? smtpServer, string? loginTheme = null)
    {
        var realm = new JsonObject
        {
            ["realm"] = spec.RealmName,
            ["displayName"] = spec.DisplayName,
            ["enabled"] = true,
            ["sslRequired"] = "external",
            // Open until the first admin accepts their invitation (GU-69 part 2 closes it)
            ["registrationAllowed"] = true,
            ["registrationEmailAsUsername"] = false,
            ["loginWithEmailAllowed"] = true,
            ["duplicateEmailsAllowed"] = false,
            ["verifyEmail"] = true,
            ["resetPasswordAllowed"] = true,
            ["rememberMe"] = false,
            // Lockout after 5 failures, waits growing by a minute up to 15
            ["bruteForceProtected"] = true,
            ["permanentLockout"] = false,
            ["failureFactor"] = 5,
            ["waitIncrementSeconds"] = 60,
            ["maxFailureWaitSeconds"] = 900,
            ["minimumQuickLoginWaitSeconds"] = 60,
            ["quickLoginCheckMilliSeconds"] = 1000,
            ["maxDeltaTimeSeconds"] = 43200,
            // Login and admin events kept 90 days
            ["eventsEnabled"] = true,
            ["eventsExpiration"] = EventsExpirationSeconds,
            ["adminEventsEnabled"] = true,
            ["adminEventsDetailsEnabled"] = true,
            // A refresh token works once
            ["revokeRefreshToken"] = true,
            ["refreshTokenMaxReuse"] = 0
        };
        ApplySettings(realm, spec.Settings);

        if (smtpServer is not null)
        {
            if (!string.IsNullOrEmpty(spec.SmtpPassword))
            {
                smtpServer["password"] = spec.SmtpPassword;
            }

            realm["smtpServer"] = smtpServer;
        }

        if (!string.IsNullOrWhiteSpace(loginTheme))
        {
            realm["loginTheme"] = loginTheme.Trim();
        }

        return realm;
    }

    /// <summary>
    /// The app client representation (design §5): authorization code with PKCE only, exact addresses; confidential, the
    /// API authenticating with its published keys, and every authorization request pushed first (GU-143).
    /// </summary>
    internal static JsonObject BuildAppClient(AppClientSpec spec)
    {
        var client = BuildAppClientBase(spec);
        KeycloakClientKeys.Apply(client, spec.PublishedKeys, requirePushedAuthorization: true);
        return client;
    }

    private static JsonObject BuildAppClientBase(AppClientSpec spec) => new()
    {
        ["clientId"] = spec.ClientId,
        ["enabled"] = true,
        ["protocol"] = "openid-connect",
        ["standardFlowEnabled"] = true,
        ["implicitFlowEnabled"] = false,
        ["directAccessGrantsEnabled"] = false,
        ["serviceAccountsEnabled"] = false,
        ["frontchannelLogout"] = true,
        ["redirectUris"] = ToArray(spec.RedirectUris),
        ["webOrigins"] = ToArray(spec.WebOrigins),
        ["attributes"] = new JsonObject
        {
            ["pkce.code.challenge.method"] = "S256",
            ["post.logout.redirect.uris"] = string.Join("##", spec.PostLogoutRedirectUris),
            ["oauth2.device.authorization.grant.enabled"] = "false",
            ["oidc.ciba.grant.enabled"] = "false"
        }
    };

    /// <summary>The password policy GroundUp sets: the length, not the username or email, no reuse; no composition rules.</summary>
    internal static string PasswordPolicy(int minLength)
        => $"length({minLength.ToString(CultureInfo.InvariantCulture)}) and notUsername and notEmail and passwordHistory({PasswordHistory})";

    private static void ApplySettings(JsonObject realm, EnterpriseRealmSettings settings)
    {
        realm["passwordPolicy"] = PasswordPolicy(settings.PasswordMinLength);
        realm["ssoSessionIdleTimeout"] = settings.Session.SsoSessionIdleSeconds;
        realm["ssoSessionMaxLifespan"] = settings.Session.SsoSessionMaxSeconds;
        realm["accessTokenLifespan"] = settings.Session.AccessTokenSeconds;
    }

    private static JsonArray ToArray(IEnumerable<string> values) => new(values.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());

    /// <summary>
    /// The shared realm's SMTP settings without the password, which Keycloak never returns (G2). Null when the shared
    /// realm has none or cannot be read; the realm is then created without email settings.
    /// </summary>
    private async Task<JsonObject?> ReadSharedSmtpAsync(CancellationToken cancellationToken)
    {
        var token = await _sharedAdminToken.GetTokenAsync(cancellationToken);
        var sharedRealm = _options.CurrentValue.SharedRealmName;
        if (token is null || string.IsNullOrWhiteSpace(sharedRealm))
        {
            _logger.LogWarning("The shared realm's SMTP settings could not be read; the new realm has no email settings");
            return null;
        }

        using var client = CreateClient(token);
        using var response = await client.GetAsync(Url($"admin/realms/{Uri.EscapeDataString(sharedRealm)}"), cancellationToken);
        if (!response.IsSuccessStatusCode
            || JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken)) is not JsonObject realm
            || realm["smtpServer"] is not JsonObject smtp
            || smtp.Count == 0)
        {
            _logger.LogWarning("The shared realm has no readable SMTP settings; the new realm has no email settings");
            return null;
        }

        var copy = (JsonObject)smtp.DeepClone();
        copy.Remove("password");
        if (string.Equals(copy["auth"]?.ToString(), "true", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning(
                "The shared realm's SMTP server needs a password, which Keycloak does not return; set auth.enterprise.smtp-password, " +
                "or the new realm cannot send email");
        }

        return copy;
    }

    private static OperationResult? Refuse(string realmName)
        => EnterpriseRealmNames.IsEnterpriseRealm(realmName)
            ? null
            : OperationResult.BadRequest($"'{realmName}' is not an enterprise realm's name.");

    private OperationResult Error(string action, string realmName, HttpStatusCode? status)
    {
        _logger.LogWarning("Keycloak refused to {Action} {RealmName}: HTTP {StatusCode}", action, realmName, (int?)status);
        return OperationResult.Fail($"The identity provider could not {action}.", 502, AuthErrorCodes.IdpError);
    }

    private async Task<KeycloakResponse> SendAsync(HttpMethod method, string path, JsonNode? body, CancellationToken cancellationToken)
    {
        var token = await _provisioningToken.GetTokenAsync(cancellationToken);
        if (token is null)
        {
            return new KeycloakResponse(null, null, OperationResult.Fail(
                "The provisioning credential is not configured or was refused.", 503, AuthErrorCodes.IdpError));
        }

        try
        {
            using var client = CreateClient(token);
            using var request = new HttpRequestMessage(method, Url(path));
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: JsonOptions);
            }

            using var response = await client.SendAsync(request, cancellationToken);
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            var parsed = string.IsNullOrWhiteSpace(text) ? null : TryParse(text);
            if ((int)response.StatusCode >= 500)
            {
                _logger.LogWarning("Keycloak {Method} {Path} failed: HTTP {StatusCode}", method.Method, path.Split('?')[0], (int)response.StatusCode);
            }

            return new KeycloakResponse(response.StatusCode, parsed, null);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Keycloak {Method} {Path} could not be reached", method.Method, path.Split('?')[0]);
            return new KeycloakResponse(null, null, OperationResult.Fail("The identity provider could not be reached.", 502, AuthErrorCodes.IdpError));
        }
    }

    private static JsonNode? TryParse(string text)
    {
        try
        {
            return JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private HttpClient CreateClient(string token)
    {
        var client = _httpClientFactory.CreateClient("KeycloakAdmin");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private string Url(string path) => $"{_options.CurrentValue.InternalBaseUrl.TrimEnd('/')}/{path}";

    [GeneratedRegex(@"length\((\d+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex LengthPolicy();

    private sealed record KeycloakResponse(HttpStatusCode? Status, JsonNode? Body, OperationResult? Failure);
}
