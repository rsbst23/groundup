using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Services.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.ClientKeys;

/// <summary>
/// GU-143 design §9: the setup wizard's keys. The first run creates an Active key for the Keycloak clients and one for
/// the provisioning client; a later run reuses them; an Active key that cannot be decrypted is replaced (G3); the
/// provisioning key is replaced when due or asked, the old one kept on the client until the next run, or removed at
/// once with immediately (D10, G10).
/// </summary>
public sealed class SetupClientKeysTests : IDisposable
{
    private readonly InMemoryClientKeyRepository _keys = new();
    private readonly ISettingsService _settings = Substitute.For<ISettingsService>();
    private readonly AuthOptions _options = new();
    private readonly IMasterKeyProvider _masterKey = Substitute.For<IMasterKeyProvider>();
    private readonly ServiceProvider _services;
    private byte[] _currentMasterKey = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();

    public SetupClientKeysTests()
    {
        _settings.GetAsync<string>(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(OperationResult<string>.NotFound());
        _settings.GetAsync<int>(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(OperationResult<int>.NotFound());
        _masterKey.GetKey().Returns(_ => _currentMasterKey);
        _services = new ServiceCollection().AddScoped<IClientKeyRepository>(_ => _keys).BuildServiceProvider();
    }

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task FirstRun_CreatesAnActiveKeyForEachPurpose_AndHandsOverTheirPublicKeys()
    {
        var setup = Setup();

        var sets = await setup.PrepareAsync(replaceProvisioningKey: false, immediately: false);
        await setup.CompleteAsync();

        var clients = _keys.All.Single(k => k.Purpose == ClientKeyPurpose.KeycloakClients);
        var provisioning = _keys.All.Single(k => k.Purpose == ClientKeyPurpose.Provisioning);
        clients.Status.Should().Be(ClientKeyStatus.Active);
        provisioning.Status.Should().Be(ClientKeyStatus.Active);
        Kids(sets.ClientsJwks).Should().Equal(clients.Kid);
        Kids(sets.ProvisioningJwks).Should().Equal(provisioning.Kid);
        sets.ClientsJwks.Should().NotContain("\"d\"", "never a private member");
    }

    [Fact]
    public async Task ASecondRun_ReusesTheKeys()
    {
        await RunAsync();
        var before = _keys.All.Select(k => k.Kid).ToList();

        var sets = await RunAsync();

        _keys.All.Select(k => k.Kid).Should().Equal(before);
        Kids(sets.ClientsJwks).Should().HaveCount(1);
    }

    [Fact]
    public async Task AKeyThatCannotBeDecrypted_IsRetiredAndReplaced()
    {
        await RunAsync();
        var old = _keys.All.Single(k => k.Purpose == ClientKeyPurpose.KeycloakClients);
        _currentMasterKey = Enumerable.Range(100, 32).Select(i => (byte)i).ToArray();

        var sets = await RunAsync();

        _keys.All.Single(k => k.Id == old.Id).Status.Should().Be(ClientKeyStatus.Retired);
        var replacement = _keys.All.Single(k => k.Purpose == ClientKeyPurpose.KeycloakClients && k.Status == ClientKeyStatus.Active);
        replacement.Id.Should().NotBe(old.Id);
        Kids(sets.ClientsJwks).Should().Equal(replacement.Kid);
    }

    [Fact]
    public async Task ReplaceProvisioningKey_TheNewKeyIsActive_AndTheOldStaysOnTheClientUntilTheNextRun()
    {
        await RunAsync();
        var old = _keys.All.Single(k => k.Purpose == ClientKeyPurpose.Provisioning);

        var sets = await RunAsync(replace: true);

        var fresh = _keys.All.Single(k => k.Purpose == ClientKeyPurpose.Provisioning && k.Status == ClientKeyStatus.Active);
        fresh.Id.Should().NotBe(old.Id);
        _keys.All.Single(k => k.Id == old.Id).Status.Should().Be(ClientKeyStatus.Retiring);
        Kids(sets.ProvisioningJwks).Should().BeEquivalentTo([old.Kid, fresh.Kid], "instances still signing with the old key keep working");
        Kids(sets.ClientsJwks).Should().HaveCount(1, "the Keycloak clients' key is not touched");

        // After the grace period the rotation erases it; the next run removes it from the client
        _keys.Set(old.Id, k => k with { ProviderReference = null });
        var next = await RunAsync();
        Kids(next.ProvisioningJwks).Should().Equal(fresh.Kid);
        _keys.All.Single(k => k.Id == old.Id).Status.Should().Be(ClientKeyStatus.Retired);
    }

    [Fact]
    public async Task ReplaceProvisioningKey_Immediately_RemovesTheOldKeyInThisRun()
    {
        await RunAsync();
        var old = _keys.All.Single(k => k.Purpose == ClientKeyPurpose.Provisioning);

        var sets = await RunAsync(replace: true, immediately: true);

        var fresh = _keys.All.Single(k => k.Purpose == ClientKeyPurpose.Provisioning && k.Status == ClientKeyStatus.Active);
        Kids(sets.ProvisioningJwks).Should().Equal(fresh.Kid);
        _keys.All.Single(k => k.Id == old.Id).Status.Should().Be(ClientKeyStatus.Retired);
    }

    [Fact]
    public async Task AProvisioningKeyNearItsDate_IsReplacedWithoutBeingAsked()
    {
        await RunAsync();
        var old = _keys.All.Single(k => k.Purpose == ClientKeyPurpose.Provisioning);
        _keys.Set(old.Id, k => k with { RotationDueAt = DateTime.UtcNow.AddDays(10) });

        await RunAsync();

        _keys.All.Single(k => k.Id == old.Id).Status.Should().Be(ClientKeyStatus.Retiring, "within the 14 days of warning-days");
    }

    [Fact]
    public async Task CompleteAsync_WithoutPrepare_Throws()
    {
        var act = () => Setup().CompleteAsync();

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    private async Task<GroundUp.Core.Dtos.Setup.SetupClientKeySets> RunAsync(bool replace = false, bool immediately = false)
    {
        var setup = Setup();
        var sets = await setup.PrepareAsync(replace, immediately);
        await setup.CompleteAsync();
        return sets;
    }

    private static IReadOnlyList<string> Kids(string jwks)
        => JsonDocument.Parse(jwks).RootElement.GetProperty("keys").EnumerateArray().Select(k => k.GetProperty("kid").GetString()!).ToList();

    /// <summary>One wizard run's objects; the provider is new each time, as after a restart, so a changed master key shows.</summary>
    private SetupClientKeys Setup()
    {
        var provider = new DatabaseClientKeyProvider(new AesGcmSettingEncryptionProvider(_masterKey));
        var options = Substitute.For<IOptionsMonitor<AuthOptions>>();
        options.CurrentValue.Returns(_options);
        var organizations = Substitute.For<IEnterpriseOrganizationRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await call.Arg<Func<CancellationToken, Task>>()(CancellationToken.None);
                return OperationResult.Ok();
            });
        var rotator = new ClientKeyRotator(_keys, organizations, unitOfWork, _settings, [provider], options, NullLogger<ClientKeyRotator>.Instance);
        var signer = new ClientAssertionSigner(
            new ActiveClientKeyCache(_services.GetRequiredService<IServiceScopeFactory>(), options, TimeProvider.System),
            [provider], TimeProvider.System, NullLogger<ClientAssertionSigner>.Instance);
        return new SetupClientKeys(_keys, rotator, signer, _settings, unitOfWork, NullLogger<SetupClientKeys>.Instance);
    }
}
