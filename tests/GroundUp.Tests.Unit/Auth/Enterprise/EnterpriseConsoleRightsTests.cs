using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Enterprise;
using GroundUp.Core.Results;
using GroundUp.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace GroundUp.Tests.Unit.Auth.Enterprise;

/// <summary>
/// GU-69 part 2, design §8: every TenantAdmin may manage the realm's identity providers, nobody else may, and the daily
/// check removes every other console right; role changes bring the realm in step.
/// </summary>
public sealed class EnterpriseConsoleRightsTests
{
    private readonly IEnterpriseOrganizationRepository _repository = Substitute.For<IEnterpriseOrganizationRepository>();
    private readonly IIdentityProviderProvisioner _provisioner = Substitute.For<IIdentityProviderProvisioner>();
    private readonly EnterpriseConsoleRights _sut;
    private readonly TenantDto _tenant;

    public EnterpriseConsoleRightsTests()
    {
        var id = Guid.NewGuid();
        _tenant = new TenantDto(id, "Acme", "acme", TenantType.Enterprise, OnboardingMode.InviteOnly, null, EnterpriseRealmNames.For(id), true);
        _provisioner.IsConfigured.Returns(true);
        _provisioner.SetIdentityProviderAdminAsync(default!, default!, default, default).ReturnsForAnyArgs(OperationResult.Ok());
        _provisioner.RemoveConsoleRightAsync(default!, default!, default!, default).ReturnsForAnyArgs(OperationResult.Ok());
        _sut = new EnterpriseConsoleRights(_repository, _provisioner, NullLogger<EnterpriseConsoleRights>.Instance);
    }

    private string Realm => _tenant.RealmName!;

    private void Given(string[] tenantAdmins, string[] full, string[]? partial = null, RealmConsoleRight[]? others = null)
    {
        _repository.ListTenantAdminIdentitiesAsync(_tenant.Id, Realm, Arg.Any<CancellationToken>()).Returns(tenantAdmins);
        _provisioner.GetConsoleAccessAsync(Realm, Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<RealmConsoleAccess>.Ok(new RealmConsoleAccess(
                full.ToHashSet(), (partial ?? []).ToHashSet(), others ?? [])));
    }

    [Fact]
    public async Task Reconcile_GrantsTenantAdminsWithoutTheRights_AndRemovesEveryoneElse()
    {
        Given(tenantAdmins: ["ana", "ben"], full: ["ben", "former"], partial: ["half"]);

        var result = await _sut.ReconcileAsync(_tenant, removeOtherRights: false, CancellationToken.None);

        result.Success.Should().BeTrue();
        await _provisioner.Received(1).SetIdentityProviderAdminAsync(Realm, "ana", true, Arg.Any<CancellationToken>());
        await _provisioner.DidNotReceive().SetIdentityProviderAdminAsync(Realm, "ben", Arg.Any<bool>(), Arg.Any<CancellationToken>());
        await _provisioner.Received(1).SetIdentityProviderAdminAsync(Realm, "former", false, Arg.Any<CancellationToken>());
        await _provisioner.Received(1).SetIdentityProviderAdminAsync(Realm, "half", false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reconcile_PartialRightsOfATenantAdmin_AreCompleted()
    {
        Given(tenantAdmins: ["ana"], full: [], partial: ["ana"]);

        await _sut.ReconcileAsync(_tenant, removeOtherRights: false, CancellationToken.None);

        await _provisioner.Received(1).SetIdentityProviderAdminAsync(Realm, "ana", true, Arg.Any<CancellationToken>());
        await _provisioner.DidNotReceive().SetIdentityProviderAdminAsync(Realm, "ana", false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reconcile_InStep_ChangesNothing()
    {
        Given(tenantAdmins: ["ana"], full: ["ana"]);

        await _sut.ReconcileAsync(_tenant, removeOtherRights: true, CancellationToken.None);

        await _provisioner.DidNotReceiveWithAnyArgs().SetIdentityProviderAdminAsync(default!, default!, default, default);
        await _provisioner.DidNotReceiveWithAnyArgs().RemoveConsoleRightAsync(default!, default!, default!, default);
    }

    [Fact]
    public async Task Reconcile_RemovingOtherRights_RemovesEachOneGroundUpDidNotGrant()
    {
        Given(tenantAdmins: ["ana"], full: ["ana"], others: [new RealmConsoleRight("ana", "realm-admin"), new RealmConsoleRight("eve", "manage-clients")]);

        await _sut.ReconcileAsync(_tenant, removeOtherRights: true, CancellationToken.None);

        await _provisioner.Received(1).RemoveConsoleRightAsync(Realm, "ana", "realm-admin", Arg.Any<CancellationToken>());
        await _provisioner.Received(1).RemoveConsoleRightAsync(Realm, "eve", "manage-clients", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reconcile_OtherRightsNotAskedFor_AreNotRead()
    {
        Given(tenantAdmins: [], full: []);

        await _sut.ReconcileAsync(_tenant, removeOtherRights: false, CancellationToken.None);

        await _provisioner.Received(1).GetConsoleAccessAsync(Realm, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reconcile_OneChangeFails_TheOthersStillRun_AndTheFailureIsReturned()
    {
        Given(tenantAdmins: ["ana", "ben"], full: ["former"]);
        _provisioner.SetIdentityProviderAdminAsync(Realm, "ana", true, Arg.Any<CancellationToken>())
            .Returns(OperationResult.Fail("down", 502, AuthErrorCodes.IdpError));

        var result = await _sut.ReconcileAsync(_tenant, removeOtherRights: false, CancellationToken.None);

        result.Success.Should().BeFalse();
        await _provisioner.Received(1).SetIdentityProviderAdminAsync(Realm, "ben", true, Arg.Any<CancellationToken>());
        await _provisioner.Received(1).SetIdentityProviderAdminAsync(Realm, "former", false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reconcile_InactiveOrganization_ChangesNothing()
    {
        var result = await _sut.ReconcileAsync(_tenant with { IsActive = false }, removeOtherRights: true, CancellationToken.None);

        result.Success.Should().BeTrue();
        await _provisioner.DidNotReceiveWithAnyArgs().GetConsoleAccessAsync(default!, default, default);
    }

    [Fact]
    public async Task RoleChangeInAnEnterpriseOrganization_BringsItsRealmInStep()
    {
        Given(tenantAdmins: ["ana"], full: []);
        _repository.GetAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<TenantDto>.Ok(_tenant));

        await CreateSync().HandleAsync(new EntityDeletedEvent<UserRoleDto> { EntityId = Guid.NewGuid(), TenantId = _tenant.Id });

        await _provisioner.Received(1).SetIdentityProviderAdminAsync(Realm, "ana", true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RoleChangeInAStandardOrganization_DoesNotCallKeycloak()
    {
        _repository.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult<TenantDto>.NotFound());

        await CreateSync().HandleAsync(new EntityCreatedEvent<UserRoleDto>
        {
            Entity = new UserRoleDto(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())
        });

        await _provisioner.DidNotReceiveWithAnyArgs().GetConsoleAccessAsync(default!, default, default);
    }

    [Fact]
    public async Task RoleChange_KeycloakDown_DoesNotThrow()
    {
        _repository.GetAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<TenantDto>.Ok(_tenant));
        _repository.ListTenantAdminIdentitiesAsync(_tenant.Id, Realm, Arg.Any<CancellationToken>()).Returns(["ana"]);
        _provisioner.GetConsoleAccessAsync(Realm, false, Arg.Any<CancellationToken>()).Throws(new HttpRequestException("down"));

        var act = () => CreateSync().HandleAsync(new EntityDeletedEvent<UserRoleDto> { EntityId = Guid.NewGuid(), TenantId = _tenant.Id });

        await act.Should().NotThrowAsync("a role change never fails because Keycloak is down; the daily check repairs it");
    }

    private EnterpriseConsoleRightsSync CreateSync()
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton(_repository);
        services.AddSingleton(_provisioner);
        services.AddScoped<EnterpriseConsoleRights>();
        return new EnterpriseConsoleRightsSync(services.BuildServiceProvider(), NullLogger<EnterpriseConsoleRightsSync>.Instance);
    }
}
