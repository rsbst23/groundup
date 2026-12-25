using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Keycloak;
using GroundUp.Auth.Repositories;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Data.Postgres;
using GroundUp.Services.Security;
using GroundUp.Services.Setup.Keycloak;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;

namespace GroundUp.Tests.Integration.Auth.Keycloak;

/// <summary>
/// GU-143 task 6.2 against a real Keycloak (26.3) and Postgres: the rotation as the API runs it (the rotator, the
/// database key provider, the signer and the Keycloak publisher, none of them stubbed) over a shared realm's admin and
/// app clients and the app clients of two enterprise realms. Between every two steps each client is sent an assertion
/// from the API's signer, and none is refused; at the end the old key is refused everywhere (design §6.3).
/// </summary>
[Collection("Keycloak")]
[Trait("Category", "Integration")]
public sealed class KeycloakClientKeyRotationTests : IClassFixture<AuthPostgresFixture>, IAsyncLifetime
{
    private const string AppClientId = "rotation-app";

    private readonly KeycloakFixture _keycloak;
    private readonly AuthPostgresFixture _postgres;
    private readonly string _sharedRealm = $"shared-{Guid.NewGuid():N}"[..20];
    private readonly string _adminClientId = $"admin-{Guid.NewGuid():N}"[..20];
    private readonly string _provisioningClientId = $"provisioning-{Guid.NewGuid():N}"[..28];
    private readonly string[] _enterpriseRealms = [$"org-{Guid.NewGuid():N}", $"org-{Guid.NewGuid():N}"];
    private readonly ISettingsService _settings = Substitute.For<ISettingsService>();
    private readonly IEnterpriseOrganizationRepository _organizations = Substitute.For<IEnterpriseOrganizationRepository>();
    private readonly IOptionsMonitor<AuthOptions> _authOptions = Substitute.For<IOptionsMonitor<AuthOptions>>();
    private readonly List<AuthDbContext> _contexts = [];
    private readonly List<string> _createdRealms = [];
    private string _algorithm = ClientKeyAlgorithms.ES256;
    private DatabaseClientKeyProvider _provider = null!;
    private ServiceProvider _services = null!;
    private ClientAssertionSigner _signer = null!;
    private AdminTokenCache _adminToken = null!;
    private ProvisioningTokenCache _provisioningToken = null!;
    private KeycloakClientKeyPublisher _publisher = null!;

    public KeycloakClientKeyRotationTests(KeycloakFixture keycloak, AuthPostgresFixture postgres)
    {
        _keycloak = keycloak;
        _postgres = postgres;
        _settings.GetAsync<string>(ClientKeySettingKeys.Algorithm, Arg.Any<CancellationToken>()).Returns(_ => OperationResult<string>.Ok(_algorithm));
        _settings.GetAsync<string>(Arg.Is<string>(k => k != ClientKeySettingKeys.Algorithm), Arg.Any<CancellationToken>()).Returns(OperationResult<string>.NotFound());
        _settings.GetAsync<int>(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(OperationResult<int>.NotFound());
        _organizations.ListRealmNamesAsync(Arg.Any<CancellationToken>()).Returns(_enterpriseRealms);
        _authOptions.CurrentValue.Returns(new AuthOptions());
    }

    private IEnumerable<Target> Targets =>
    [
        new(_sharedRealm, _adminClientId, IsAppClient: false),
        new(_sharedRealm, AppClientId, IsAppClient: true),
        .. _enterpriseRealms.Select(realm => new Target(realm, AppClientId, IsAppClient: true))
    ];

    public async Task InitializeAsync()
    {
        // The API's side: its keys in Postgres, encrypted under a master key, read by the signer as in production
        await using (var context = _postgres.CreateContext())
        {
            await context.ClientKeys.ExecuteDeleteAsync();
        }

        var masterKey = Substitute.For<IMasterKeyProvider>();
        masterKey.GetKey().Returns(Enumerable.Range(0, 32).Select(i => (byte)i).ToArray());
        _provider = new DatabaseClientKeyProvider(new AesGcmSettingEncryptionProvider(masterKey));
        _services = new ServiceCollection()
            .AddScoped(_ => _postgres.CreateContext())
            .AddScoped<IClientKeyRepository>(sp => new ClientKeyRepository(sp.GetRequiredService<AuthDbContext>(), new PostgresUniqueConstraintDetector()))
            .BuildServiceProvider();
        _signer = new ClientAssertionSigner(
            new ActiveClientKeyCache(_services.GetRequiredService<IServiceScopeFactory>(), _authOptions, TimeProvider.System),
            [_provider], TimeProvider.System, NullLogger<ClientAssertionSigner>.Instance);

        var now = DateTime.UtcNow;
        (await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, now)).Should().Be(ClientKeyRotationStep.FirstKeyCreated);
        (await Rotator().CreateAsync(ClientKeyPurpose.Provisioning, ClientKeyStatus.Active, now, default)).Should().NotBeNull();

        // Keycloak's side, as the setup wizard leaves it: the shared realm's admin and app clients and the master
        // realm's provisioning client, each carrying its purpose's key
        var master = await _keycloak.GetAdminTokenAsync();
        var admin = new KeycloakAdminHttpClient(_keycloak.CreateHttpClient(), NullLogger<KeycloakAdminHttpClient>.Instance);
        using (var client = Authorized(master))
        {
            (await client.PostAsJsonAsync($"{_keycloak.BaseUrl}/admin/realms", new { realm = _sharedRealm, enabled = true })).EnsureSuccessStatusCode();
            _createdRealms.Add(_sharedRealm);
            (await client.PostAsJsonAsync($"{_keycloak.BaseUrl}/admin/realms/{_sharedRealm}/clients", AppClient())).EnsureSuccessStatusCode();
        }

        var adminClient = await admin.CreateServiceAccountClientAsync(_keycloak.BaseUrl, _sharedRealm, master, _adminClientId, default);
        await admin.AddServiceAccountRolesAsync(_keycloak.BaseUrl, _sharedRealm, master, adminClient.Id,
            KeycloakAdminHttpClient.RequiredRealmManagementRoles, default);
        var clientsJwks = await JwksAsync(ClientKeyPurpose.KeycloakClients);
        await admin.ConfigureSignedJwtAsync(_keycloak.BaseUrl, _sharedRealm, master, adminClient.Id, clientsJwks, default);
        var appClient = await admin.GetClientByClientIdAsync(_keycloak.BaseUrl, _sharedRealm, master, AppClientId, default);
        await admin.ConfigureSignedJwtAsync(_keycloak.BaseUrl, _sharedRealm, master, appClient!.Id, clientsJwks, default);
        var provisioning = await admin.EnsureProvisioningClientAsync(_keycloak.BaseUrl, master, _provisioningClientId, default);
        await admin.ConfigureSignedJwtAsync(_keycloak.BaseUrl, KeycloakAdminHttpClient.MasterRealm, master,
            provisioning.ClientInternalId, await JwksAsync(ClientKeyPurpose.Provisioning), default);

        // The API's Keycloak calls, signing with its keys
        var options = new KeycloakOptions
        {
            InternalBaseUrl = _keycloak.BaseUrl,
            PublicBaseUrl = _keycloak.BaseUrl,
            SharedRealmName = _sharedRealm,
            AdminClientId = _adminClientId,
            AppClientId = AppClientId,
            ProvisioningClientId = _provisioningClientId
        };
        var monitor = Substitute.For<IOptionsMonitor<KeycloakOptions>>();
        monitor.CurrentValue.Returns(options);
        monitor.OnChange(Arg.Any<Action<KeycloakOptions, string?>>()).Returns(Substitute.For<IDisposable>());
        var factory = _keycloak.CreateHttpClientFactory();
        var authentication = new KeycloakClientAuthentication(
            factory, monitor, _signer, new KeycloakIssuerCache(factory, monitor, NullLogger<KeycloakIssuerCache>.Instance),
            NullLogger<KeycloakClientAuthentication>.Instance);
        _adminToken = new AdminTokenCache(monitor, authentication, NullLogger<AdminTokenCache>.Instance);
        _provisioningToken = new ProvisioningTokenCache(monitor, authentication, NullLogger<AdminTokenCache>.Instance);
        _publisher = new KeycloakClientKeyPublisher(factory, monitor, _adminToken, _provisioningToken, NullLogger<KeycloakClientKeyPublisher>.Instance);

        // Two enterprise realms, created by the provisioning client as GU-69 does, their app clients with the keys
        var provisioner = new KeycloakIdentityProviderProvisioner(
            factory, monitor, _provisioningToken, _adminToken, NullLogger<KeycloakIdentityProviderProvisioner>.Instance,
            Options.Create(new AuthOptions()));
        var keys = PublishedClientKeys.ToJwks(await PublishedAsync(ClientKeyPurpose.KeycloakClients));
        foreach (var realm in _enterpriseRealms)
        {
            var created = await provisioner.CreateRealmAsync(new EnterpriseRealmSpec(realm, realm, new EnterpriseRealmSettings(15, new RealmSessionSpec(900, 28800, 900))));
            created.Success.Should().BeTrue(created.Message);
            _createdRealms.Add(realm);
            var appCreated = await provisioner.CreateAppClientAsync(realm, new AppClientSpec(
                AppClientId, [KeycloakFixture.AppRedirectUri], ["http://localhost:5000/"], ["http://localhost:5000"], keys));
            appCreated.Success.Should().BeTrue(appCreated.Message);
        }
    }

    public async Task DisposeAsync()
    {
        using (var client = Authorized(await _keycloak.GetAdminTokenAsync()))
        {
            foreach (var realm in _createdRealms)
            {
                await client.DeleteAsync($"{_keycloak.BaseUrl}/admin/realms/{realm}");
            }

            var found = await client.GetFromJsonAsync<JsonArray>($"{_keycloak.BaseUrl}/admin/realms/master/clients?clientId={_provisioningClientId}");
            if (found is { Count: > 0 })
            {
                await client.DeleteAsync($"{_keycloak.BaseUrl}/admin/realms/master/clients/{found[0]!["id"]!.GetValue<string>()}");
            }
        }

        _adminToken?.Dispose();
        _provisioningToken?.Dispose();
        foreach (var context in _contexts)
        {
            await context.DisposeAsync();
        }

        if (_services is not null)
        {
            await _services.DisposeAsync();
        }

        _provider?.Dispose();
    }

    [Fact]
    public async Task FullRotation_Es256ToPs256_EveryClientAcceptsTheApiAtEveryStep_AndTheOldKeyIsRefusedAfter()
    {
        var now = DateTime.UtcNow;
        await EveryClientAcceptsTheApiAsync("before the rotation");
        var old = await ActiveAsync();
        old.Algorithm.Should().Be(ClientKeyAlgorithms.ES256);

        // The algorithm setting applies at the next rotation
        _algorithm = ClientKeyAlgorithms.PS256;
        (await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, now, startRotation: true)).Should().Be(ClientKeyRotationStep.NewKeyCreated);
        var fresh = (await KeysAsync()).Single(k => k.Status == ClientKeyStatus.New);
        fresh.Algorithm.Should().Be(ClientKeyAlgorithms.PS256);
        await EveryClientAcceptsTheApiAsync("(a) New key created");

        (await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, now)).Should().Be(ClientKeyRotationStep.Published);
        await EveryClientCarriesAsync(old.Kid, fresh.Kid);
        await EveryClientAcceptsTheApiAsync("(b) both keys published");

        (await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, now)).Should().Be(ClientKeyRotationStep.Activated);
        await EveryClientAcceptsTheApiAsync("(c) activated, the signer not yet reloaded");

        // Every instance reloads its Active key within a minute; this one now
        _signer.Invalidate(ClientKeyPurpose.KeycloakClients);
        (await HeaderOfNextAssertionAsync()).Should().Be((ClientKeyAlgorithms.PS256, fresh.Kid));
        await EveryClientAcceptsTheApiAsync("(c) activated, signing with the New key");

        var later = now.AddMinutes(new AuthOptions().ClientKeyRetiringGraceMinutes);
        (await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, later)).Should().Be(ClientKeyRotationStep.Retired);
        await EveryClientCarriesAsync(fresh.Kid);
        await EveryClientAcceptsTheApiAsync("(d) old key retired");
        await EveryClientRefusesAsync(old);
        (await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, later)).Should().Be(ClientKeyRotationStep.None);
    }

    [Fact]
    public async Task Rotation_Immediately_RemovesTheOldKeyFromEveryClientWithoutTheGracePeriod()
    {
        var now = DateTime.UtcNow;
        var old = await ActiveAsync();
        (await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, now, startRotation: true)).Should().Be(ClientKeyRotationStep.NewKeyCreated);
        (await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, now)).Should().Be(ClientKeyRotationStep.Published);
        (await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, now)).Should().Be(ClientKeyRotationStep.Activated);
        var fresh = await ActiveAsync();
        _signer.Invalidate(ClientKeyPurpose.KeycloakClients);

        (await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, now, immediately: true)).Should().Be(ClientKeyRotationStep.Retired);

        await EveryClientCarriesAsync(fresh.Kid);
        await EveryClientRefusesAsync(old);
        await EveryClientAcceptsTheApiAsync("after the immediate removal");
        var retired = (await KeysAsync()).Single(k => k.Id == old.Id);
        retired.Status.Should().Be(ClientKeyStatus.Retired);
        retired.ProviderReference.Should().BeNull();
    }

    private sealed record Target(string Realm, string ClientId, bool IsAppClient);

    /// <summary>
    /// Each client is sent a new assertion from the API's signer: the admin client asks for a token, an app client
    /// exchanges a code that does not exist (accepted as a client, refused as a grant).
    /// </summary>
    private async Task EveryClientAcceptsTheApiAsync(string step)
    {
        foreach (var target in Targets)
        {
            var assertion = await _signer.CreateAsync(ClientKeyPurpose.KeycloakClients, target.ClientId, await ClientAssertions.IssuerAsync(_keycloak, target.Realm));
            assertion.Success.Should().BeTrue(assertion.Message);
            var response = await SendAsync(target, assertion.Data!);

            response.IsInvalidClient.Should().BeFalse($"{step}: {target.Realm}/{target.ClientId} answered {response}");
            if (target.IsAppClient)
            {
                response.Error.Should().Be("invalid_grant", $"{step}: {target.Realm}/{target.ClientId} answered {response}");
            }
            else
            {
                response.Status.Should().Be(HttpStatusCode.OK, $"{step}: {target.Realm}/{target.ClientId} answered {response}");
            }
        }
    }

    /// <summary>Every client refuses an assertion signed with <paramref name="key"/>, whose private half the test kept.</summary>
    private async Task EveryClientRefusesAsync(ClientKey key)
    {
        // The database provider's reference is the encrypted key itself, so a copy taken earlier still signs
        foreach (var target in Targets)
        {
            var assertion = await ClientAssertions.SignedAsync(key.Algorithm, key.Kid, target.ClientId,
                await ClientAssertions.IssuerAsync(_keycloak, target.Realm),
                data => _provider.SignAsync(_references[key.Id], key.Algorithm, data));
            var response = await SendAsync(target, assertion);
            response.IsInvalidClient.Should().BeTrue($"{target.Realm}/{target.ClientId} answered {response}");
        }
    }

    /// <summary>Every client carries exactly <paramref name="kids"/>, read back through the master realm's admin.</summary>
    private async Task EveryClientCarriesAsync(params string[] kids)
    {
        using var client = Authorized(await _keycloak.GetAdminTokenAsync());
        foreach (var target in Targets)
        {
            var found = await client.GetFromJsonAsync<JsonArray>(
                $"{_keycloak.BaseUrl}/admin/realms/{target.Realm}/clients?clientId={target.ClientId}");
            KeycloakClientKeys.ReadKids(found![0]!.AsObject()).Should().BeEquivalentTo(kids, $"{target.Realm}/{target.ClientId}");
        }
    }

    private Task<TokenResponse> SendAsync(Target target, string assertion)
        => ClientAssertions.PostTokenAsync(_keycloak, target.Realm, target.IsAppClient
            ? ClientAssertions.UnknownCode(target.ClientId, assertion)
            : ClientAssertions.ClientCredentials(target.ClientId, assertion));

    private async Task<(string Alg, string Kid)> HeaderOfNextAssertionAsync()
    {
        var assertion = await _signer.CreateAsync(ClientKeyPurpose.KeycloakClients, _adminClientId, "header-check");
        using var header = JsonDocument.Parse(Base64UrlEncoder.Decode(assertion.Data!.Split('.')[0]));
        return (header.RootElement.GetProperty("alg").GetString()!, header.RootElement.GetProperty("kid").GetString()!);
    }

    private readonly Dictionary<Guid, string> _references = [];

    /// <summary>The Active KeycloakClients key; its provider reference is kept so the test can sign with it after it is erased.</summary>
    private async Task<ClientKey> ActiveAsync()
    {
        var active = (await KeysAsync()).Single(k => k.Purpose == ClientKeyPurpose.KeycloakClients && k.Status == ClientKeyStatus.Active);
        _references[active.Id] = active.ProviderReference!;
        return active;
    }

    private async Task<List<ClientKey>> KeysAsync()
    {
        await using var context = _postgres.CreateContext();
        return await context.ClientKeys.AsNoTracking().Where(k => k.Purpose == ClientKeyPurpose.KeycloakClients).ToListAsync();
    }

    private async Task<IReadOnlyList<StoredClientKeyDto>> PublishedAsync(ClientKeyPurpose purpose)
    {
        using var scope = _services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IClientKeyRepository>().ListPublishedAsync(purpose);
    }

    private async Task<string> JwksAsync(ClientKeyPurpose purpose)
        => PublishedClientKeys.ToJwksDocument(PublishedClientKeys.ToJwks(await PublishedAsync(purpose)));

    /// <summary>One run of the rotation, as one API instance does it: its own connection, the real publisher.</summary>
    private ClientKeyRotator Rotator()
    {
        var context = _postgres.CreateContext();
        _contexts.Add(context);
        var detector = new PostgresUniqueConstraintDetector();
        return new ClientKeyRotator(
            new ClientKeyRepository(context, detector),
            _organizations,
            new AuthDbContextUnitOfWork(context, detector, new GroundUp.Data.Postgres.Outbox.PostgresOutboxStore<AuthDbContext>(context, new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), false), NullLogger<AuthDbContextUnitOfWork>.Instance),
            _settings,
            [_provider],
            _authOptions,
            NullLogger<ClientKeyRotator>.Instance,
            _publisher);
    }

    private static object AppClient() => new
    {
        clientId = AppClientId,
        enabled = true,
        publicClient = true,
        standardFlowEnabled = true,
        directAccessGrantsEnabled = false,
        redirectUris = new[] { KeycloakFixture.AppRedirectUri }
    };

    private HttpClient Authorized(string token)
    {
        var client = _keycloak.CreateHttpClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
