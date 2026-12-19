using FluentAssertions;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Auth.Tests.Common.Fixtures;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Services.Security;
using GroundUp.Tests.Common.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.ClientKeys;

/// <summary>
/// GU-143 design §6.5: the background run does nothing before the identity provider's admin access is set up or
/// without a publisher (G1, G17), takes a whole rotation in one run when nothing is in the way, and warns once a day
/// about a key GroundUp cannot replace itself as its date nears.
/// </summary>
public sealed class ClientKeyRotationSweeperTests : IDisposable
{
    private readonly InMemoryClientKeyRepository _keys = new();
    private readonly FakeClientKeyPublisher _publisher = new();
    private readonly ISettingsService _settings = Substitute.For<ISettingsService>();
    private readonly CapturingLoggerProvider _logs = new();
    private readonly DateTime _now = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
    private ServiceProvider? _services;

    public ClientKeyRotationSweeperTests()
    {
        _settings.GetAsync<string>(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(OperationResult<string>.NotFound());
        _settings.GetAsync<int>(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(OperationResult<int>.NotFound());
    }

    public void Dispose()
    {
        _services?.Dispose();
        _logs.Dispose();
    }

    [Fact]
    public async Task WithoutAPublisher_DoesNothing()
    {
        (await Sweeper(withPublisher: false).SweepOnceAsync(_now, CancellationToken.None)).Should().BeTrue();

        _keys.All.Should().BeEmpty();
    }

    [Fact]
    public async Task BeforeTheAdminAccessIsSetUp_DoesNothing()
    {
        _publisher.IsConfigured = false;

        await Sweeper().SweepOnceAsync(_now, CancellationToken.None);

        _keys.All.Should().BeEmpty();
    }

    [Fact]
    public async Task OneRun_CreatesTheFirstKey_AndPublishesItInTheCheck()
    {
        await Sweeper().SweepOnceAsync(_now, CancellationToken.None);

        var key = _keys.All.Should().ContainSingle().Subject;
        key.Status.Should().Be(ClientKeyStatus.Active);
        FakeClientKeyPublisher.SharedTargets.Should().AllSatisfy(t => _publisher.KidsOf(t).Should().BeEquivalentTo([key.Kid]));
    }

    [Fact]
    public async Task ADueKey_IsActiveAfterOneRun_AndRetiredAfterTheGracePeriod()
    {
        var sweeper = Sweeper();
        await sweeper.SweepOnceAsync(_now, CancellationToken.None);
        var old = _keys.All.Single();

        await sweeper.SweepOnceAsync(old.RotationDueAt, CancellationToken.None);

        _keys.All.Single(k => k.Id == old.Id).Status.Should().Be(ClientKeyStatus.Retiring);
        var fresh = _keys.All.Single(k => k.Status == ClientKeyStatus.Active);

        await sweeper.SweepOnceAsync(old.RotationDueAt.AddMinutes(new AuthOptions().ClientKeyRetiringGraceMinutes), CancellationToken.None);

        _keys.All.Single(k => k.Id == old.Id).Status.Should().Be(ClientKeyStatus.Retired);
        FakeClientKeyPublisher.SharedTargets.Should().AllSatisfy(t => _publisher.KidsOf(t).Should().BeEquivalentTo([fresh.Kid]));
    }

    [Fact]
    public async Task AnImportedKeyNearItsDate_IsWarnedAboutOnceADay()
    {
        var sweeper = Sweeper();
        await sweeper.SweepOnceAsync(_now, CancellationToken.None);
        var key = _keys.All.Single();
        _keys.Set(key.Id, k => k with { Origin = ClientKeyOrigin.Imported, RotationDueAt = _now.AddDays(10) });

        await sweeper.SweepOnceAsync(_now.AddMinutes(5), CancellationToken.None);
        await sweeper.SweepOnceAsync(_now.AddMinutes(10), CancellationToken.None);
        Warnings(key.Kid).Should().HaveCount(1);

        await sweeper.SweepOnceAsync(_now.AddDays(1), CancellationToken.None);
        Warnings(key.Kid).Should().HaveCount(2);
    }

    [Fact]
    public async Task AGeneratedKeyNearItsDate_IsNotWarnedAbout()
    {
        var sweeper = Sweeper();
        await sweeper.SweepOnceAsync(_now, CancellationToken.None);
        var key = _keys.All.Single();

        await sweeper.SweepOnceAsync(key.RotationDueAt.AddDays(-3), CancellationToken.None);

        Warnings(key.Kid).Should().BeEmpty("it is replaced automatically");
    }

    [Fact]
    public async Task TheProvisioningKeyNearItsDate_IsWarnedAbout_WithTheSetupStep()
    {
        var sweeper = Sweeper();
        var provider = _services!.GetRequiredService<IClientKeyProvider>();
        var created = await provider.CreateAsync("ES256");
        using (var scope = _services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ClientKeyRotator>().SaveAsync(
                ClientKeyPurpose.Provisioning, ClientKeyStatus.Active, "database", created, "ES256",
                ClientKeyOrigin.Generated, _now.AddDays(-85), CancellationToken.None);
        }

        await sweeper.SweepOnceAsync(_now, CancellationToken.None);

        var key = _keys.All.Single(k => k.Purpose == ClientKeyPurpose.Provisioning);
        Warnings(key.Kid).Should().ContainSingle().Which.Message.Should().Contain("replaceProvisioningKey").And.Contain("client-keys/repair");
    }

    private IReadOnlyList<CapturedLog> Warnings(string kid)
        => _logs.All.Where(l => l.Level == LogLevel.Warning && l["Kid"] == kid).ToList();

    private ClientKeyRotationSweeper Sweeper(bool withPublisher = true)
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.AddProvider(_logs).SetMinimumLevel(LogLevel.Debug));
        services.AddSingleton<IClientKeyRepository>(_keys);
        var organizations = Substitute.For<IEnterpriseOrganizationRepository>();
        organizations.ListRealmNamesAsync(Arg.Any<CancellationToken>()).Returns(Array.Empty<string>());
        services.AddSingleton(organizations);
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await call.Arg<Func<CancellationToken, Task>>()(CancellationToken.None);
                return OperationResult.Ok();
            });
        services.AddSingleton(unitOfWork);
        services.AddSingleton(_settings);
        services.AddSingleton<IClientKeyProvider>(new DatabaseClientKeyProvider(Encryption()));
        var options = Substitute.For<IOptionsMonitor<AuthOptions>>();
        options.CurrentValue.Returns(new AuthOptions());
        services.AddSingleton(options);
        if (withPublisher)
        {
            services.AddSingleton<IClientKeyPublisher>(_publisher);
        }

        services.AddScoped(sp => ActivatorUtilities.CreateInstance<ClientKeyRotator>(sp, sp.GetServices<IClientKeyProvider>()));
        services.AddSingleton<ClientKeyRotationSweeper>();
        _services = services.BuildServiceProvider();
        return _services.GetRequiredService<ClientKeyRotationSweeper>();
    }

    private static AesGcmSettingEncryptionProvider Encryption()
    {
        var masterKey = Substitute.For<IMasterKeyProvider>();
        masterKey.GetKey().Returns(Enumerable.Range(0, 32).Select(i => (byte)i).ToArray());
        return new AesGcmSettingEncryptionProvider(masterKey);
    }
}
