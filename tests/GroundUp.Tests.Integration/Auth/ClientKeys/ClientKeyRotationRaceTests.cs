using Microsoft.Extensions.DependencyInjection;
using FluentAssertions;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Repositories;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Auth.Tests.Common.Fixtures;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Data.Postgres;
using GroundUp.Services.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Integration.Auth.ClientKeys;

/// <summary>
/// GU-143 design §6.4 against real Postgres: several API instances rotate at the same moment, each with its own
/// connection, and the database's indexes and conditional updates keep exactly one New key and then one Active key.
/// </summary>
[Collection("AuthPostgres")]
public sealed class ClientKeyRotationRaceTests : AuthIntegrationTestBase, IAsyncLifetime, IDisposable
{
    private const int Instances = 4;

    private readonly FakeClientKeyPublisher _publisher = new();
    private readonly DatabaseClientKeyProvider _provider;
    private readonly ISettingsService _settings = Substitute.For<ISettingsService>();
    private readonly List<AuthDbContext> _contexts = [];

    public ClientKeyRotationRaceTests(AuthPostgresFixture fixture) : base(fixture)
    {
        var masterKey = Substitute.For<IMasterKeyProvider>();
        masterKey.GetKey().Returns(Enumerable.Range(0, 32).Select(i => (byte)i).ToArray());
        _provider = new DatabaseClientKeyProvider(new AesGcmSettingEncryptionProvider(masterKey));
        _settings.GetAsync<string>(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(OperationResult<string>.NotFound());
        _settings.GetAsync<int>(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(OperationResult<int>.NotFound());
    }

    // Only these tests and ClientKeyRepositoryTests use the table; each starts from it empty
    public Task InitializeAsync() => DbContext.ClientKeys.ExecuteDeleteAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose()
    {
        _provider.Dispose();
        foreach (var context in _contexts)
        {
            context.Dispose();
        }
    }

    [Fact]
    public async Task FirstKey_ManyInstancesAtOnce_OneActiveKey()
    {
        var now = DateTime.UtcNow;

        var steps = await Task.WhenAll(Enumerable.Range(0, Instances).Select(_ => Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, now)));

        // An instance that starts after another saved the key finds it and has nothing to do
        steps.Should().OnlyContain(s => s == ClientKeyRotationStep.FirstKeyCreated || s == ClientKeyRotationStep.None);
        steps.Should().Contain(ClientKeyRotationStep.FirstKeyCreated);
        (await Keys()).Should().ContainSingle(k => k.Status == ClientKeyStatus.Active);
        (await Keys()).Should().HaveCount(1, "the losers saved nothing");
    }

    [Fact]
    public async Task ARotation_ManyInstancesAtEveryStep_OneNewKey_ThenOneActiveKey_AndNoSignatureWithoutAPublishedKey()
    {
        var now = DateTime.UtcNow;
        await Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, now);
        await Rotator().CheckAllAsync(now);
        var old = (await Keys()).Single();

        // (a) every instance at once
        await Task.WhenAll(Enumerable.Range(0, Instances).Select(_ =>
            Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, now, startRotation: true)));
        (await Keys()).Should().ContainSingle(k => k.Status == ClientKeyStatus.New);

        // (b) then (c), every instance at once each time
        for (var round = 0; round < 2; round++)
        {
            await Task.WhenAll(Enumerable.Range(0, Instances).Select(_ => Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, now)));
        }

        var keys = await Keys();
        keys.Should().ContainSingle(k => k.Status == ClientKeyStatus.Active).Which.Id.Should().NotBe(old.Id);
        keys.Should().ContainSingle(k => k.Status == ClientKeyStatus.Retiring).Which.Id.Should().Be(old.Id);
        var active = keys.Single(k => k.Status == ClientKeyStatus.Active);
        FakeClientKeyPublisher.SharedTargets.Should().AllSatisfy(t => _publisher.KidsOf(t).Should().Contain(active.Kid, "it was published before it was activated"));

        // (d) after the grace period, every instance at once
        var later = now.AddMinutes(new AuthOptions().ClientKeyRetiringGraceMinutes);
        await Task.WhenAll(Enumerable.Range(0, Instances).Select(_ => Rotator().AdvanceAsync(ClientKeyPurpose.KeycloakClients, later)));

        var retired = (await Keys()).Single(k => k.Id == old.Id);
        retired.Status.Should().Be(ClientKeyStatus.Retired);
        retired.ProviderReference.Should().BeNull();
        FakeClientKeyPublisher.SharedTargets.Should().AllSatisfy(t => _publisher.KidsOf(t).Should().BeEquivalentTo([active.Kid]));
    }

    private async Task<List<ClientKey>> Keys()
    {
        await using var context = Fixture.CreateContext();
        return await context.ClientKeys.AsNoTracking().ToListAsync();
    }

    /// <summary>One API instance: its own connection, repository, unit of work and rotator; one shared identity provider.</summary>
    private ClientKeyRotator Rotator()
    {
        var context = Fixture.CreateContext();
        _contexts.Add(context);
        var detector = new PostgresUniqueConstraintDetector();
        var options = Substitute.For<IOptionsMonitor<AuthOptions>>();
        options.CurrentValue.Returns(new AuthOptions());
        return new ClientKeyRotator(
            new ClientKeyRepository(context, detector),
            new EnterpriseOrganizationRepository(context, detector),
            new AuthDbContextUnitOfWork(context, detector, new GroundUp.Data.Postgres.Outbox.PostgresOutboxStore<AuthDbContext>(context, new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), false), NullLogger<AuthDbContextUnitOfWork>.Instance),
            _settings,
            [_provider],
            options,
            NullLogger<ClientKeyRotator>.Instance,
            _publisher);
    }
}
