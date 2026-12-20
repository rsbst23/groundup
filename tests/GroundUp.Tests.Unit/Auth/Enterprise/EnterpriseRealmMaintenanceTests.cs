using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Auth.Services.Enterprise;
using GroundUp.Auth.Services.Session;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace GroundUp.Tests.Unit.Auth.Enterprise;

/// <summary>
/// GU-69 design §9 and §9a: the provisioning sweep removes unfinished creations (realm first, rows only once the
/// realm is gone), realms are kept in step with the settings, and a settings change reaches the realms it concerns.
/// </summary>
public sealed class EnterpriseRealmMaintenanceTests
{
    private static readonly EnterpriseRealmSettings Wanted = new(15, new RealmSessionSpec(900, 28800, 900));

    private readonly IEnterpriseOrganizationRepository _repository = Substitute.For<IEnterpriseOrganizationRepository>();
    private readonly IIdentityProviderProvisioner _provisioner = Substitute.For<IIdentityProviderProvisioner>();
    private readonly ISessionPolicyProvider _sessions = Substitute.For<ISessionPolicyProvider>();
    private readonly ISettingsService _settings = Substitute.For<ISettingsService>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly EnterpriseRealmMaintenance _sut;

    public EnterpriseRealmMaintenanceTests()
    {
        _provisioner.IsConfigured.Returns(true);
        _provisioner.DeleteRealmAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        _provisioner.UpdateRealmSettingsAsync(Arg.Any<string>(), Arg.Any<EnterpriseRealmSettings>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult.Ok());
        _repository.RemoveProvisioningAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        _sessions.GetPolicyForTenantAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new SessionPolicy(TimeSpan.FromMinutes(15), TimeSpan.FromHours(8)));
        _settings.GetAsync<int>(EnterpriseSettingKeys.PasswordMinLength, Arg.Any<CancellationToken>()).Returns(OperationResult<int>.Ok(15));
        _unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(async ci =>
            {
                await ci.Arg<Func<CancellationToken, Task>>()(CancellationToken.None);
                return OperationResult.Ok();
            });

        _sut = new EnterpriseRealmMaintenance(_repository, _provisioner, new EnterpriseRealmSettingsResolver(_sessions, _settings),
            _unitOfWork, NullLogger<EnterpriseRealmMaintenance>.Instance);
    }

    private static TenantDto Tenant(bool active = true)
    {
        var id = Guid.NewGuid();
        return new TenantDto(id, "Acme", $"acme-{id:N}"[..12], TenantType.Enterprise, OnboardingMode.InviteOnly, null,
            EnterpriseRealmNames.For(id), active);
    }

    // ── The sweep ─────────────────────────────────────────────────

    [Fact]
    public async Task RemoveStale_DeletesTheRealmThenTheRows()
    {
        var stale = Tenant(active: false);
        var cutoff = DateTime.UtcNow.AddMinutes(-10);
        _repository.ListStaleProvisioningAsync(cutoff, Arg.Any<CancellationToken>()).Returns([stale]);

        (await _sut.RemoveStaleAsync(cutoff, CancellationToken.None)).Should().Be(1);

        Received.InOrder(() =>
        {
            _provisioner.DeleteRealmAsync(stale.RealmName!, Arg.Any<CancellationToken>());
            _repository.RemoveProvisioningAsync(stale.Id, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task RemoveStale_TheRealmCannotBeDeleted_KeepsTheRowsForTheNextSweep_AndGoesOn()
    {
        var stuck = Tenant(active: false);
        var other = Tenant(active: false);
        _repository.ListStaleProvisioningAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns([stuck, other]);
        _provisioner.DeleteRealmAsync(stuck.RealmName!, Arg.Any<CancellationToken>()).Returns(OperationResult.Fail("down", 502));

        (await _sut.RemoveStaleAsync(DateTime.UtcNow, CancellationToken.None)).Should().Be(1);

        await _repository.DidNotReceive().RemoveProvisioningAsync(stuck.Id, Arg.Any<CancellationToken>());
        await _repository.Received(1).RemoveProvisioningAsync(other.Id, Arg.Any<CancellationToken>());
    }

    // ── Keeping realms in step ────────────────────────────────────

    [Fact]
    public async Task Sync_AlreadyInStep_ChangesNothing()
    {
        var tenant = Tenant();
        _provisioner.GetRealmSettingsAsync(tenant.RealmName!, Arg.Any<CancellationToken>()).Returns(OperationResult<EnterpriseRealmSettings>.Ok(Wanted));

        (await _sut.SyncAsync(tenant, CancellationToken.None)).Data.Should().BeFalse();

        await _provisioner.DidNotReceiveWithAnyArgs().UpdateRealmSettingsAsync(default!, default!, default);
    }

    [Fact]
    public async Task Sync_Different_UpdatesTheRealmToTheSettings()
    {
        var tenant = Tenant();
        _provisioner.GetRealmSettingsAsync(tenant.RealmName!, Arg.Any<CancellationToken>())
            .Returns(OperationResult<EnterpriseRealmSettings>.Ok(Wanted with { PasswordMinLength = 12 }));

        (await _sut.SyncAsync(tenant, CancellationToken.None)).Data.Should().BeTrue();

        await _provisioner.Received(1).UpdateRealmSettingsAsync(tenant.RealmName!, Wanted, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Sync_AnInactiveOrganization_IsLeftAlone()
    {
        (await _sut.SyncAsync(Tenant(active: false), CancellationToken.None)).Data.Should().BeFalse();

        await _provisioner.DidNotReceiveWithAnyArgs().GetRealmSettingsAsync(default!, default);
    }

    [Fact]
    public async Task SyncAll_OneFails_TheOthersStillRun()
    {
        var failing = Tenant();
        var fine = Tenant();
        _repository.ListActiveAsync(Arg.Any<CancellationToken>()).Returns([failing, fine]);
        _provisioner.GetRealmSettingsAsync(failing.RealmName!, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("down"));
        _provisioner.GetRealmSettingsAsync(fine.RealmName!, Arg.Any<CancellationToken>())
            .Returns(OperationResult<EnterpriseRealmSettings>.Ok(Wanted with { Session = new RealmSessionSpec(60, 60, 60) }));

        (await _sut.SyncAllAsync(CancellationToken.None)).Should().Be(1);
    }

    // ── The sweeper ───────────────────────────────────────────────

    [Fact]
    public async Task Sweeper_RemovesWhatIsOlderThanTheTimeout_AndChecksRealmsOncePerInterval()
    {
        _repository.ListStaleProvisioningAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns([]);
        _repository.ListActiveAsync(Arg.Any<CancellationToken>()).Returns([]);
        var sweeper = CreateSweeper(withProvisioner: true);
        var now = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);

        await sweeper.SweepOnceAsync(now, CancellationToken.None);
        await sweeper.SweepOnceAsync(now.AddMinutes(5), CancellationToken.None);
        await sweeper.SweepOnceAsync(now.AddHours(24), CancellationToken.None);

        await _repository.Received(1).ListStaleProvisioningAsync(now.AddMinutes(-10), Arg.Any<CancellationToken>());
        // Twice per realm check: the settings, then the console rights (GU-69 part 2)
        await _repository.Received(4).ListActiveAsync(Arg.Any<CancellationToken>());
        // Registration closing runs on every sweep
        await _repository.Received(3).ListRegistrationToCloseAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Sweeper_WithoutAProvisioner_DoesNothing()
    {
        var sweeper = CreateSweeper(withProvisioner: false);

        (await sweeper.SweepOnceAsync(DateTime.UtcNow, CancellationToken.None)).Should().BeTrue();

        await _repository.DidNotReceiveWithAnyArgs().ListStaleProvisioningAsync(default, default);
    }

    [Fact]
    public async Task Sweeper_NotConfigured_DoesNothing()
    {
        _provisioner.IsConfigured.Returns(false);
        var sweeper = CreateSweeper(withProvisioner: true);

        await sweeper.SweepOnceAsync(DateTime.UtcNow, CancellationToken.None);

        await _repository.DidNotReceiveWithAnyArgs().ListStaleProvisioningAsync(default, default);
    }

    // ── A settings change ─────────────────────────────────────────

    [Fact]
    public async Task SettingChanged_AnotherKey_IsIgnored()
    {
        await CreateSync().HandleAsync(Changed("auth.invitations.lifetime-hours", ScopeIds.System));

        await _repository.DidNotReceiveWithAnyArgs().ListActiveAsync(default);
    }

    [Fact]
    public async Task SettingChanged_AtSystem_UpdatesEveryRealm()
    {
        _repository.ListActiveAsync(Arg.Any<CancellationToken>()).Returns([]);

        await CreateSync().HandleAsync(Changed(EnterpriseSettingKeys.PasswordMinLength, ScopeIds.System));

        await _repository.Received(1).ListActiveAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SettingChanged_AtAnEnterpriseOrganization_UpdatesItsRealm()
    {
        var tenant = Tenant();
        _repository.GetAsync(tenant.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<TenantDto>.Ok(tenant));
        _provisioner.GetRealmSettingsAsync(tenant.RealmName!, Arg.Any<CancellationToken>())
            .Returns(OperationResult<EnterpriseRealmSettings>.Ok(Wanted with { PasswordMinLength = 9 }));

        await CreateSync().HandleAsync(Changed(SessionSettingKeys.TokenLifetimeMinutes, tenant.Id));

        await _provisioner.Received(1).UpdateRealmSettingsAsync(tenant.RealmName!, Wanted, Arg.Any<CancellationToken>());
        await _repository.DidNotReceiveWithAnyArgs().ListActiveAsync(default);
    }

    [Fact]
    public async Task SettingChanged_KeycloakFails_DoesNotThrow()
    {
        _repository.ListActiveAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("db down"));

        var act = () => CreateSync().HandleAsync(Changed(SessionSettingKeys.AbsoluteLifetimeMinutes, ScopeIds.System));

        await act.Should().NotThrowAsync("a settings write never fails because a realm could not be updated");
    }

    // ── Registration after the first admin (GU-69 part 2) ─────────

    [Fact]
    public async Task CloseRegistration_ClosesTheRealmThenRecordsIt()
    {
        var tenant = Tenant();
        _provisioner.SetRegistrationAllowedAsync(tenant.RealmName!, false, Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());

        var result = await _sut.CloseRegistrationAsync(tenant, CancellationToken.None);

        result.Success.Should().BeTrue();
        Received.InOrder(() =>
        {
            _provisioner.SetRegistrationAllowedAsync(tenant.RealmName!, false, Arg.Any<CancellationToken>());
            _repository.MarkRegistrationClosedAsync(tenant.Id, Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task CloseRegistration_KeycloakFails_RecordsNothingSoTheSweepTriesAgain()
    {
        var tenant = Tenant();
        _provisioner.SetRegistrationAllowedAsync(tenant.RealmName!, false, Arg.Any<CancellationToken>())
            .Returns(OperationResult.Fail("down", 502, "IDP_ERROR"));

        var result = await _sut.CloseRegistrationAsync(tenant, CancellationToken.None);

        result.Success.Should().BeFalse();
        await _repository.DidNotReceiveWithAnyArgs().MarkRegistrationClosedAsync(default, default, default);
    }

    [Fact]
    public async Task CloseAllRegistration_ClosesEachListedRealm_AndOneFailureDoesNotStopTheOthers()
    {
        var failing = Tenant();
        var closing = Tenant();
        _repository.ListRegistrationToCloseAsync(Arg.Any<CancellationToken>()).Returns([failing, closing]);
        _provisioner.SetRegistrationAllowedAsync(failing.RealmName!, false, Arg.Any<CancellationToken>())
            .Throws(new HttpRequestException("down"));
        _provisioner.SetRegistrationAllowedAsync(closing.RealmName!, false, Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());

        (await _sut.CloseAllRegistrationAsync(CancellationToken.None)).Should().Be(1);

        await _repository.Received(1).MarkRegistrationClosedAsync(closing.Id, Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncAll_RegistrationClosedEarlier_KeepsItClosed()
    {
        var closed = Tenant() with { RegistrationClosedAt = DateTime.UtcNow.AddDays(-3) };
        var open = Tenant();
        _repository.ListActiveAsync(Arg.Any<CancellationToken>()).Returns([closed, open]);
        _provisioner.SetRegistrationAllowedAsync(Arg.Any<string>(), false, Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        _provisioner.GetRealmSettingsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(OperationResult<EnterpriseRealmSettings>.Ok(Wanted));

        await _sut.SyncAllAsync(CancellationToken.None);

        await _provisioner.Received(1).SetRegistrationAllowedAsync(closed.RealmName!, false, Arg.Any<CancellationToken>());
        await _provisioner.DidNotReceive().SetRegistrationAllowedAsync(open.RealmName!, Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FirstAdminAccepted_ClosesRegistration()
    {
        var tenant = Tenant();
        _repository.GetAsync(tenant.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<TenantDto>.Ok(tenant));
        _provisioner.SetRegistrationAllowedAsync(tenant.RealmName!, false, Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());

        await CreateFirstAdminHandler().HandleAsync(Accepted(tenant.Id, InvitationKind.FirstAdmin));

        await _provisioner.Received(1).SetRegistrationAllowedAsync(tenant.RealmName!, false, Arg.Any<CancellationToken>());
        await _repository.Received(1).MarkRegistrationClosedAsync(tenant.Id, Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task InvitationAccepted_OtherKind_LeavesRegistration_ButBringsConsoleRightsInStep()
    {
        var tenant = Tenant() with { RegistrationClosedAt = DateTime.UtcNow };
        _repository.GetAsync(tenant.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<TenantDto>.Ok(tenant));
        _repository.ListTenantAdminIdentitiesAsync(tenant.Id, tenant.RealmName!, Arg.Any<CancellationToken>()).Returns(["kc-admin"]);
        _provisioner.GetConsoleAccessAsync(tenant.RealmName!, false, Arg.Any<CancellationToken>())
            .Returns(OperationResult<RealmConsoleAccess>.Ok(new RealmConsoleAccess(new HashSet<string>(), new HashSet<string>(), [])));
        _provisioner.SetIdentityProviderAdminAsync(tenant.RealmName!, "kc-admin", true, Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());

        await CreateFirstAdminHandler().HandleAsync(Accepted(tenant.Id, InvitationKind.Member));

        await _provisioner.DidNotReceiveWithAnyArgs().SetRegistrationAllowedAsync(default!, default, default);
        await _provisioner.Received(1).SetIdentityProviderAdminAsync(tenant.RealmName!, "kc-admin", true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FirstAdminAccepted_KeycloakDown_DoesNotThrow()
    {
        var tenant = Tenant();
        _repository.GetAsync(tenant.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<TenantDto>.Ok(tenant));
        _provisioner.SetRegistrationAllowedAsync(tenant.RealmName!, false, Arg.Any<CancellationToken>())
            .Throws(new HttpRequestException("down"));

        var act = () => CreateFirstAdminHandler().HandleAsync(Accepted(tenant.Id, InvitationKind.FirstAdmin));

        await act.Should().NotThrowAsync("the acceptance is committed; the sweep closes registration later");
    }

    private EnterpriseInvitationAcceptedHandler CreateFirstAdminHandler()
        => new(Services(withProvisioner: true), NullLogger<EnterpriseInvitationAcceptedHandler>.Instance);

    private static GroundUp.Auth.Services.Events.InvitationAccepted Accepted(Guid tenantId, InvitationKind kind)
        => new() { InvitationId = Guid.NewGuid(), Kind = kind, TenantId = tenantId };

    private ServiceProvider Services(bool withProvisioner)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton(_repository);
        services.AddSingleton(_sessions);
        services.AddSingleton(_settings);
        services.AddSingleton(_unitOfWork);
        if (withProvisioner)
        {
            services.AddSingleton(_provisioner);
        }

        services.AddScoped<EnterpriseRealmSettingsResolver>();
        services.AddScoped<EnterpriseRealmMaintenance>();
        services.AddScoped<EnterpriseConsoleRights>();
        return services.BuildServiceProvider();
    }

    private EnterpriseProvisioningSweeper CreateSweeper(bool withProvisioner)
    {
        var options = Substitute.For<IOptionsMonitor<AuthOptions>>();
        options.CurrentValue.Returns(new AuthOptions());
        return new EnterpriseProvisioningSweeper(
            Services(withProvisioner).GetRequiredService<IServiceScopeFactory>(), options, NullLogger<EnterpriseProvisioningSweeper>.Instance);
    }

    private EnterpriseRealmSettingsSync CreateSync()
        => new(Services(withProvisioner: true), NullLogger<EnterpriseRealmSettingsSync>.Instance);

    private static SettingChangedEvent Changed(string key, Guid scopeId)
        => new() { SettingKey = key, LevelId = Guid.NewGuid(), ScopeId = scopeId, NewValue = "1" };
}
