using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Auth.Tests.Common.Fixtures;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Services.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.ClientKeys;

/// <summary>
/// GU-143 design §6.3: every state of the rotation with an in-memory keys table and identity provider: the first key,
/// a due rotation through (a) to (d), Rotate now, immediately, a target that fails and recovers, a client still being
/// created, a realm deleted by hand (G12), imported keys never rotated, the provisioning client's erase-only step
/// (G10), a provider or algorithm that names nothing usable, the daily check, and two rotators on one table.
/// </summary>
public sealed class ClientKeyRotatorTests : IDisposable
{
    private const string Realm = "org-0123456789abcdef0123456789abcdef";

    private readonly InMemoryClientKeyRepository _keys = new();
    private readonly FakeClientKeyPublisher _publisher = new();
    private readonly IEnterpriseOrganizationRepository _organizations = Substitute.For<IEnterpriseOrganizationRepository>();
    private readonly ISettingsService _settings = Substitute.For<ISettingsService>();
    private readonly DatabaseClientKeyProvider _provider = new(Encryption());
    private readonly AuthOptions _options = new();
    private DateTime _now = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);

    public ClientKeyRotatorTests()
    {
        _organizations.ListRealmNamesAsync(Arg.Any<CancellationToken>()).Returns(new[] { Realm });
        _settings.GetAsync<string>(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(OperationResult<string>.NotFound());
        _settings.GetAsync<int>(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(OperationResult<int>.NotFound());
    }

    public void Dispose() => _provider.Dispose();

    private static IReadOnlyList<ClientKeyTarget> AllTargets =>
        [.. FakeClientKeyPublisher.SharedTargets, FakeClientKeyPublisher.EnterpriseTarget(Realm)];

    [Fact]
    public async Task NoKeyAtAll_CreatesTheFirst_Active_WithTheDefaults()
    {
        var step = await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now);

        step.Should().Be(ClientKeyRotationStep.FirstKeyCreated);
        var key = _keys.All.Should().ContainSingle().Subject;
        key.Status.Should().Be(ClientKeyStatus.Active);
        key.Algorithm.Should().Be(ClientKeyAlgorithms.ES256);
        key.Provider.Should().Be("database");
        key.Origin.Should().Be(ClientKeyOrigin.Generated);
        key.RotationDueAt.Should().Be(_now.AddDays(90));
        key.ActivatedAt.Should().Be(_now);
        key.PublicJwk.Should().Contain($"\"kid\":\"{key.Kid}\"");
    }

    [Fact]
    public async Task NotDue_DoesNothing()
    {
        await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now);

        (await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now.AddDays(89))).Should().Be(ClientKeyRotationStep.None);
        _keys.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Due_RotatesThroughEveryStep_AndEveryClientEndsWithOnlyTheNewKey()
    {
        var old = await FirstKeyPublishedAsync();
        _now = old.RotationDueAt;

        (await Advance()).Should().Be(ClientKeyRotationStep.NewKeyCreated);
        var fresh = _keys.All.Single(k => k.Status == ClientKeyStatus.New);

        (await Advance()).Should().Be(ClientKeyRotationStep.Published);
        AllTargets.Should().AllSatisfy(t => _publisher.KidsOf(t).Should().BeEquivalentTo([old.Kid, fresh.Kid]));

        (await Advance()).Should().Be(ClientKeyRotationStep.Activated);
        _keys.All.Single(k => k.Id == fresh.Id).Status.Should().Be(ClientKeyStatus.Active);
        _keys.All.Single(k => k.Id == old.Id).Status.Should().Be(ClientKeyStatus.Retiring);

        (await Advance()).Should().Be(ClientKeyRotationStep.None, "the old key stays published for the grace period");
        _now = _now.AddMinutes(_options.ClientKeyRetiringGraceMinutes);

        (await Advance()).Should().Be(ClientKeyRotationStep.Retired);
        var retired = _keys.All.Single(k => k.Id == old.Id);
        retired.Status.Should().Be(ClientKeyStatus.Retired);
        retired.ProviderReference.Should().BeNull("its private key is erased");
        AllTargets.Should().AllSatisfy(t => _publisher.KidsOf(t).Should().BeEquivalentTo([fresh.Kid]));
        (await Advance()).Should().Be(ClientKeyRotationStep.None);
    }

    [Fact]
    public async Task StartRotation_RotatesAKeyThatIsNotDue()
    {
        await FirstKeyPublishedAsync();

        (await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now, startRotation: true))
            .Should().Be(ClientKeyRotationStep.NewKeyCreated);
    }

    [Fact]
    public async Task Immediately_RemovesTheOldKey_WithoutTheGracePeriod()
    {
        var old = await FirstKeyPublishedAsync();
        await RotateToActiveAsync();

        var step = await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now, immediately: true);

        step.Should().Be(ClientKeyRotationStep.Retired);
        _keys.All.Single(k => k.Id == old.Id).Status.Should().Be(ClientKeyStatus.Retired);
        AllTargets.Should().AllSatisfy(t => _publisher.KidsOf(t).Should().NotContain(old.Kid));
    }

    [Fact]
    public async Task ATargetThatFails_HoldsTheNewKeyBack_UntilItRecovers()
    {
        await FirstKeyPublishedAsync();
        await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now, startRotation: true);
        var failing = FakeClientKeyPublisher.EnterpriseTarget(Realm);
        _publisher.SetFailing(failing, true);

        (await Advance()).Should().Be(ClientKeyRotationStep.PublishPending);
        (await Advance()).Should().Be(ClientKeyRotationStep.PublishPending, "it is not activated while a client lacks it");
        _keys.All.Should().ContainSingle(k => k.Status == ClientKeyStatus.Active && k.PublishedAt == null);
        _keys.All.Single(k => k.Status == ClientKeyStatus.Active).TargetsBehind.Should().Be(1);

        _publisher.SetFailing(failing, false);
        (await Advance()).Should().Be(ClientKeyRotationStep.Published);
        (await Advance()).Should().Be(ClientKeyRotationStep.Activated);
    }

    [Fact]
    public async Task AClientStillBeingCreated_IsBehind_ButARealmDeletedByHand_IsSkipped()
    {
        await FirstKeyPublishedAsync();
        await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now, startRotation: true);
        var enterprise = FakeClientKeyPublisher.EnterpriseTarget(Realm);

        _publisher.SetClientMissing(enterprise, true);
        (await Advance()).Should().Be(ClientKeyRotationStep.PublishPending);

        _publisher.SetClientMissing(enterprise, false);
        _publisher.SetRealmMissing(Realm, true);
        (await Advance()).Should().Be(ClientKeyRotationStep.Published, "a missing enterprise realm does not stall rotation (G12)");
    }

    [Fact]
    public async Task AMissingSharedRealm_IsNeverSkipped()
    {
        await FirstKeyPublishedAsync();
        await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now, startRotation: true);

        _publisher.SetRealmMissing("shared", true);

        (await Advance()).Should().Be(ClientKeyRotationStep.PublishPending);
    }

    [Fact]
    public async Task AnImportedActiveKey_IsNeverRotatedAutomatically()
    {
        var key = await FirstKeyPublishedAsync();
        _keys.Set(key.Id, k => k with { Origin = ClientKeyOrigin.Imported });

        (await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, key.RotationDueAt.AddDays(30)))
            .Should().Be(ClientKeyRotationStep.None);
        (await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now, startRotation: true))
            .Should().Be(ClientKeyRotationStep.NewKeyCreated, "Rotate now goes back to a generated key");
    }

    [Fact]
    public async Task TheProvisioningPurpose_OnlyErasesARetiringKey_AndNeverWritesAClient()
    {
        var created = await _provider.CreateAsync(ClientKeyAlgorithms.ES256);
        var retiring = (await Rotator().SaveAsync(
            ClientKeyPurpose.Provisioning, ClientKeyStatus.Retiring, "database", created, ClientKeyAlgorithms.ES256,
            ClientKeyOrigin.Generated, _now, CancellationToken.None))!;
        _keys.Set(retiring.Id, k => k with { RetiringAt = _now });

        (await Rotator().AdvanceAsync(ClientKeyPurpose.Provisioning, _now)).Should().Be(ClientKeyRotationStep.None);
        _now = _now.AddMinutes(_options.ClientKeyRetiringGraceMinutes);
        (await Rotator().AdvanceAsync(ClientKeyPurpose.Provisioning, _now)).Should().Be(ClientKeyRotationStep.Erased);

        var row = _keys.All.Single(k => k.Id == retiring.Id);
        row.Status.Should().Be(ClientKeyStatus.Retiring, "it stays on the provisioning client until the next setup run");
        row.ProviderReference.Should().BeNull();
        _publisher.Writes.Should().BeEmpty();
        (await Rotator().AdvanceAsync(ClientKeyPurpose.Provisioning, _now)).Should().Be(ClientKeyRotationStep.None);
    }

    [Fact]
    public async Task AnUnregisteredProvider_Blocks_AndTheKeyInUseStays()
    {
        var key = await FirstKeyPublishedAsync();
        _settings.GetAsync<string>(ClientKeySettingKeys.Provider, Arg.Any<CancellationToken>()).Returns(OperationResult<string>.Ok("aws-kms"));

        (await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now, startRotation: true)).Should().Be(ClientKeyRotationStep.Blocked);

        _keys.All.Should().ContainSingle(k => k.Id == key.Id && k.Status == ClientKeyStatus.Active);
        _keys.All.Should().ContainSingle("no New key was created");
    }

    [Fact]
    public async Task TheAlgorithmSetting_AppliesToTheNextKey()
    {
        await FirstKeyPublishedAsync();
        _settings.GetAsync<string>(ClientKeySettingKeys.Algorithm, Arg.Any<CancellationToken>()).Returns(OperationResult<string>.Ok("PS256"));

        await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now, startRotation: true);

        _keys.All.Single(k => k.Status == ClientKeyStatus.New).Algorithm.Should().Be(ClientKeyAlgorithms.PS256);
        _keys.All.Single(k => k.Status == ClientKeyStatus.Active).Algorithm.Should().Be(ClientKeyAlgorithms.ES256);
    }

    [Fact]
    public async Task TheRotationDaysSetting_SetsTheNextDate()
    {
        _settings.GetAsync<int>(ClientKeySettingKeys.RotationDays, Arg.Any<CancellationToken>()).Returns(OperationResult<int>.Ok(30));

        await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now);

        _keys.All.Single().RotationDueAt.Should().Be(_now.AddDays(30));
    }

    [Fact]
    public async Task CheckAllAsync_PutsBackKeysChangedByHand_AndRecordsTheResult()
    {
        var key = await FirstKeyPublishedAsync();
        var app = FakeClientKeyPublisher.SharedTargets[1];
        _publisher.SetKidsByHand(app, "someone-elses-key");

        var behind = await Rotator().CheckAllAsync(_now);

        behind.Should().Be(0);
        _publisher.KidsOf(app).Should().BeEquivalentTo([key.Kid]);
        var recorded = _keys.All.Single();
        recorded.LastVerifiedAt.Should().Be(_now);
        recorded.TargetsBehind.Should().Be(0);
    }

    [Fact]
    public async Task CheckAllAsync_DoesNotWriteAClientThatIsAlreadyRight()
    {
        await FirstKeyPublishedAsync();
        var writesBefore = _publisher.Writes.Values.Sum();

        await Rotator().CheckAllAsync(_now);

        _publisher.Writes.Values.Sum().Should().Be(writesBefore);
    }

    [Fact]
    public async Task TwoRotators_OnOneTable_CreateOneNewKey_AndActivateItOnce()
    {
        await FirstKeyPublishedAsync();
        var one = Rotator();
        var two = Rotator();

        await Task.WhenAll(
            one.AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now, startRotation: true),
            two.AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now, startRotation: true));
        _keys.All.Should().ContainSingle(k => k.Status == ClientKeyStatus.New);

        await Task.WhenAll(one.AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now), two.AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now));
        await Task.WhenAll(one.AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now), two.AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now));

        _keys.All.Should().ContainSingle(k => k.Status == ClientKeyStatus.Active);
        _keys.All.Should().ContainSingle(k => k.Status == ClientKeyStatus.Retiring);
    }

    private async Task<StoredClientKeyDto> FirstKeyPublishedAsync()
    {
        await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now);
        await Rotator().CheckAllAsync(_now);
        return _keys.All.Single(k => k.Status == ClientKeyStatus.Active);
    }

    private async Task RotateToActiveAsync()
    {
        await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now, startRotation: true);
        await Advance();
        await Advance();
    }

    private Task<ClientKeyRotationStep> Advance() => Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, _now);

    private ClientKeyRotator Rotator()
    {
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await call.Arg<Func<CancellationToken, Task>>()(CancellationToken.None);
                return OperationResult.Ok();
            });
        var options = Substitute.For<IOptionsMonitor<AuthOptions>>();
        options.CurrentValue.Returns(_options);
        return new ClientKeyRotator(_keys, _organizations, unitOfWork, _settings, [_provider], options,
            NullLogger<ClientKeyRotator>.Instance, _publisher);
    }

    private static AesGcmSettingEncryptionProvider Encryption()
    {
        var masterKey = Substitute.For<IMasterKeyProvider>();
        masterKey.GetKey().Returns(Enumerable.Range(0, 32).Select(i => (byte)i).ToArray());
        return new AesGcmSettingEncryptionProvider(masterKey);
    }
}
