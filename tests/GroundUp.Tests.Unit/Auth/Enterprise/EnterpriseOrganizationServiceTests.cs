using FluentAssertions;
using FluentValidation;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Core.Validators;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Auth.Services.Enterprise;
using GroundUp.Auth.Services.Invitations;
using GroundUp.Auth.Services.Roles;
using GroundUp.Auth.Services.Session;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace GroundUp.Tests.Unit.Auth.Enterprise;

/// <summary>
/// GU-69 Requirements 3, 6 and 7 (design §7, §8): who may create an enterprise organization, the configuration and
/// validation checks, the limits, the order of the steps, the undo of every failure, and the first-admin invitation.
/// </summary>
public sealed class EnterpriseOrganizationServiceTests
{
    private const string Email = "admin@acme.example";
    private const string SharedRealm = "shared";

    private readonly Guid _callerId = Guid.NewGuid();
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly IIdentityProviderAdminService _idpAdmin = Substitute.For<IIdentityProviderAdminService>();
    private readonly IIdentityProviderProvisioner _provisioner = Substitute.For<IIdentityProviderProvisioner>();
    private readonly IEnterpriseOrganizationRepository _repository = Substitute.For<IEnterpriseOrganizationRepository>();
    private readonly IClientKeyRepository _clientKeys = Substitute.For<IClientKeyRepository>();
    private readonly IInvitationRepository _invitations = Substitute.For<IInvitationRepository>();
    private readonly IUserTenantRepository _memberships = Substitute.For<IUserTenantRepository>();
    private readonly IRoleRepository _roles = Substitute.For<IRoleRepository>();
    private readonly IScopeLevelRegistry _levels = Substitute.For<IScopeLevelRegistry>();
    private readonly IRoleGrantWriter _grants = Substitute.For<IRoleGrantWriter>();
    private readonly ISessionPolicyProvider _sessions = Substitute.For<ISessionPolicyProvider>();
    private readonly ISettingsService _settings = Substitute.For<ISettingsService>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IInvitationEmailSender _emails = Substitute.For<IInvitationEmailSender>();
    private readonly TenantDto _tenant;
    private readonly EnterpriseOrganizationService _sut;

    public EnterpriseOrganizationServiceTests()
    {
        var tenantId = Guid.NewGuid();
        _tenant = new TenantDto(tenantId, "Acme", "acme", TenantType.Enterprise, OnboardingMode.InviteOnly, null,
            EnterpriseRealmNames.For(tenantId), IsActive: false);

        _currentUser.UserId.Returns(_callerId);
        _permissions.IsSystemAdminAsync(_callerId, Arg.Any<CancellationToken>()).Returns(true);

        // Configured: credential, public URL on the default domain, accept URL, app client
        _provisioner.IsConfigured.Returns(true);
        GivenSetting(EnterpriseSettingKeys.PublicUrl, "http://localhost:5173");
        GivenSetting("auth.application.default-domain", "localhost");
        GivenSetting(InvitationSettingKeys.AcceptUrl, "http://localhost:5173/invite/{token}");
        GivenSetting(EnterpriseSettingKeys.Creation, EnterpriseSettingKeys.CreationSystemAdmins);
        GivenSetting(EnterpriseSettingKeys.MaxOrganizations, 50);
        GivenSetting(EnterpriseSettingKeys.MaxPerCreator, 1);
        GivenSetting(EnterpriseSettingKeys.PasswordMinLength, 15);
        GivenSetting(InvitationSettingKeys.LifetimeHours, 168);
        _sessions.GetPolicyForTenantAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new SessionPolicy(TimeSpan.FromMinutes(15), TimeSpan.FromHours(8)));

        // The unit of work runs the operation; an exception propagates, as with the real one
        _unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(async ci =>
            {
                await ci.Arg<Func<CancellationToken, Task>>()(CancellationToken.None);
                return OperationResult.Ok();
            });

        // Every step succeeds unless a test says otherwise
        _repository.CountAsync(Arg.Any<CancellationToken>()).Returns(0);
        _repository.CountCreatedByAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(0);
        _repository.AddProvisioningAsync("Acme", "acme", Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<TenantDto>.Ok(_tenant, statusCode: 201));
        _repository.ActivateAsync(tenantId, Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        _repository.RemoveProvisioningAsync(tenantId, Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        _provisioner.CreateRealmAsync(Arg.Any<EnterpriseRealmSpec>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        _provisioner.CreateAppClientAsync(Arg.Any<string>(), Arg.Any<AppClientSpec>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        _provisioner.DeleteRealmAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());

        var adminRole = new RoleDto(Guid.NewGuid(), AuthRoleNames.TenantAdmin, null, RoleType.System, Guid.Empty, true);
        var tenantLevel = new ScopeLevelDto(Guid.NewGuid(), ScopeLevelKeys.Tenant, "Tenant", null, null, true, true, 1);
        _levels.GetAsync(ScopeLevelKeys.Tenant, Arg.Any<CancellationToken>()).Returns(tenantLevel);
        _roles.GetLevelAdminAsync(tenantLevel.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<RoleDto>.Ok(adminRole));
        _users.AddAsync(Arg.Any<UserDto>(), Arg.Any<CancellationToken>())
            .Returns(ci => OperationResult<UserDto>.Ok(ci.Arg<UserDto>() with { Id = Guid.NewGuid() }));
        _memberships.AddForTenantAsync(Arg.Any<UserTenantDto>(), Arg.Any<CancellationToken>())
            .Returns(ci => OperationResult<UserTenantDto>.Ok(ci.Arg<UserTenantDto>()));
        _grants.GrantAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<RoleAssignmentSource>(), true, Arg.Any<CancellationToken>())
            .Returns(ci => OperationResult<RoleGrantResult>.Ok(
                new RoleGrantResult(new UserRoleDto(Guid.NewGuid(), ci.ArgAt<Guid>(0), ci.ArgAt<Guid>(1), ci.ArgAt<Guid>(2)), Created: true)));
        _invitations.AddAsync(Arg.Any<InvitationDto>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(ci => OperationResult<InvitationDto>.Ok(ci.Arg<InvitationDto>() with { Id = Guid.NewGuid() }, statusCode: 201));

        _clientKeys.ListPublishedAsync(ClientKeyPurpose.KeycloakClients, Arg.Any<CancellationToken>()).Returns(Array.Empty<StoredClientKeyDto>());
        var keycloak = Substitute.For<IOptionsMonitor<KeycloakOptions>>();
        keycloak.CurrentValue.Returns(new KeycloakOptions { SharedRealmName = SharedRealm, AppClientId = "project-tracker-app" });

        var firstAdmins = new FirstAdminInvitations(_users, _memberships, _invitations, _roles, _levels, _grants, _settings, _emails,
            NullLogger<FirstAdminInvitations>.Instance);
        _sut = new EnterpriseOrganizationService(
            _currentUser, _permissions, _users, _idpAdmin, _provisioner, _repository, _invitations, _memberships, firstAdmins, _grants,
            FlowHandlerTestDoubles.AccessRevoker(), new EnterpriseRealmSettingsResolver(_sessions, _settings), _settings, _unitOfWork, new CreateEnterpriseOrganizationDtoValidator(),
            new ReservedSlugs(applicationSlugs: ["projects"]), keycloak, Options.Create(new AuthOptions()),
            new PublishedClientKeys(_clientKeys), NullLogger<EnterpriseOrganizationService>.Instance);
    }

    private static CreateEnterpriseOrganizationDto Request(string slug = "acme") => new("Acme", slug, Email);

    // ── Who ───────────────────────────────────────────────────────

    [Fact]
    public async Task Create_NotSignedIn_401()
    {
        _currentUser.UserId.Returns(Guid.Empty);

        (await _sut.CreateAsync(Request())).StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task Create_NotASystemAdmin_SelfServiceOff_403AndNothingWritten()
    {
        GivenNotSystemAdmin();

        var result = await _sut.CreateAsync(Request());

        result.StatusCode.Should().Be(403);
        result.ErrorCode.Should().Be(AuthErrorCodes.SystemAdminRequired);
        await _repository.DidNotReceiveWithAnyArgs().AddProvisioningAsync(default!, default!, default, default);
    }

    [Fact]
    public async Task Create_SelfService_UnverifiedEmail_403()
    {
        GivenNotSystemAdmin();
        GivenSetting(EnterpriseSettingKeys.Creation, EnterpriseSettingKeys.CreationVerifiedUsers);
        GivenCallerAccount(emailVerified: false);

        var result = await _sut.CreateAsync(Request());

        result.ErrorCode.Should().Be(AuthErrorCodes.EmailNotVerified);
    }

    [Fact]
    public async Task Create_SelfService_AnEnterpriseAccount_IsRefused()
    {
        GivenNotSystemAdmin();
        GivenSetting(EnterpriseSettingKeys.Creation, EnterpriseSettingKeys.CreationVerifiedUsers);
        GivenCallerAccount(emailVerified: true, realmName: "org-1");

        (await _sut.CreateAsync(Request())).ErrorCode.Should().Be(AuthErrorCodes.EmailNotVerified);
    }

    [Fact]
    public async Task Create_SelfService_VerifiedEmail_CreatesIt_AndChecksTheCallersLimit()
    {
        GivenNotSystemAdmin();
        GivenSetting(EnterpriseSettingKeys.Creation, EnterpriseSettingKeys.CreationVerifiedUsers);
        GivenCallerAccount(emailVerified: true);

        var result = await _sut.CreateAsync(Request());

        result.StatusCode.Should().Be(201);
        await _repository.Received(1).CountCreatedByAsync(_callerId.ToString(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_SelfService_CallersLimitReached_422()
    {
        GivenNotSystemAdmin();
        GivenSetting(EnterpriseSettingKeys.Creation, EnterpriseSettingKeys.CreationVerifiedUsers);
        GivenCallerAccount(emailVerified: true);
        _repository.CountCreatedByAsync(_callerId.ToString(), Arg.Any<CancellationToken>()).Returns(1);

        var result = await _sut.CreateAsync(Request());

        result.ErrorCode.Should().Be(AuthErrorCodes.EnterpriseLimitReached);
        result.Message.Should().Contain("You have");
        await _repository.DidNotReceiveWithAnyArgs().AddProvisioningAsync(default!, default!, default, default);
    }

    [Fact]
    public async Task Create_SystemAdmin_IsNotBoundByThePerPersonLimit()
    {
        _repository.CountCreatedByAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(99);

        (await _sut.CreateAsync(Request())).StatusCode.Should().Be(201);
    }

    // ── Configured, valid ─────────────────────────────────────────

    [Fact]
    public async Task Create_NoProvisioningCredential_422NotConfigured()
    {
        _provisioner.IsConfigured.Returns(false);

        (await _sut.CreateAsync(Request())).ErrorCode.Should().Be(AuthErrorCodes.EnterpriseNotConfigured);
    }

    [Theory]
    [InlineData("")]
    [InlineData("https://other.example")]
    [InlineData("http://localhost:5173/app")]
    public async Task Create_NoValidPublicUrl_422NotConfigured(string publicUrl)
    {
        GivenSetting(EnterpriseSettingKeys.PublicUrl, publicUrl);

        (await _sut.CreateAsync(Request())).ErrorCode.Should().Be(AuthErrorCodes.EnterpriseNotConfigured);
    }

    [Fact]
    public async Task Create_NoAcceptUrl_422()
    {
        GivenSetting(InvitationSettingKeys.AcceptUrl, "");

        (await _sut.CreateAsync(Request())).ErrorCode.Should().Be(AuthErrorCodes.InvitationUrlNotConfigured);
    }

    [Fact]
    public async Task Create_InvalidSlug_400WithAFieldError()
    {
        var result = await _sut.CreateAsync(Request(slug: "Not A Slug"));

        result.StatusCode.Should().Be(400);
        result.FieldErrors.Should().ContainSingle().Which.Field.Should().Be("slug");
    }

    [Fact]
    public async Task Create_ReservedSlug_400WithAFieldError()
    {
        var result = await _sut.CreateAsync(Request(slug: "projects"));

        result.StatusCode.Should().Be(400);
        result.FieldErrors.Should().ContainSingle().Which.Field.Should().Be("slug");
    }

    // ── Limits, slug ──────────────────────────────────────────────

    [Fact]
    public async Task Create_DeploymentLimitReached_422AndNothingWritten()
    {
        _repository.CountAsync(Arg.Any<CancellationToken>()).Returns(50);

        var result = await _sut.CreateAsync(Request());

        result.ErrorCode.Should().Be(AuthErrorCodes.EnterpriseLimitReached);
        await _repository.DidNotReceiveWithAnyArgs().AddProvisioningAsync(default!, default!, default, default);
    }

    [Fact]
    public async Task Create_TheLimitIsCountedUnderTheLock()
    {
        await _sut.CreateAsync(Request());

        Received.InOrder(() =>
        {
            _repository.LockCreationAsync(Arg.Any<CancellationToken>());
            _repository.CountAsync(Arg.Any<CancellationToken>());
            _repository.AddProvisioningAsync("Acme", "acme", Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task Create_SlugTaken_409AndNoRealm()
    {
        _repository.AddProvisioningAsync("Acme", "acme", Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<TenantDto>.Fail("taken", 409, "SLUG_COLLISION"));

        var result = await _sut.CreateAsync(Request());

        result.StatusCode.Should().Be(409);
        result.ErrorCode.Should().Be("SLUG_COLLISION");
        await _provisioner.DidNotReceiveWithAnyArgs().CreateRealmAsync(default!, default);
    }

    // ── The steps ─────────────────────────────────────────────────

    [Fact]
    public async Task Create_Success_RunsTheStepsInOrder_AndReturnsTheOrganization()
    {
        var result = await _sut.CreateAsync(Request());

        result.StatusCode.Should().Be(201);
        result.Data.Should().BeEquivalentTo(
            new EnterpriseOrganizationDto(
                _tenant.Id, "Acme", "acme", "http://acme.localhost:5173", Email, FirstAdminInvitationSent: true, FirstAdminAcceptUrl: ""),
            options => options.Excluding(o => o.FirstAdminAcceptUrl));
        // The creator gets the emailed link itself (GU-69 part 3)
        await _emails.Received(1).SendAsync(
            Arg.Is<InvitationEmail>(e => e.AcceptUrl == result.Data!.FirstAdminAcceptUrl), Arg.Any<CancellationToken>());
        result.Data!.FirstAdminAcceptUrl.Should().StartWith("http://acme.localhost:5173/invite/");
        Received.InOrder(() =>
        {
            _repository.AddProvisioningAsync("Acme", "acme", Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
            _provisioner.CreateRealmAsync(Arg.Any<EnterpriseRealmSpec>(), Arg.Any<CancellationToken>());
            _provisioner.CreateAppClientAsync(_tenant.RealmName!, Arg.Any<AppClientSpec>(), Arg.Any<CancellationToken>());
            _invitations.AddAsync(Arg.Any<InvitationDto>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
            _repository.ActivateAsync(_tenant.Id, Arg.Any<CancellationToken>());
            _grants.PublishGrantedAsync(Arg.Any<RoleGrantResult>(), Arg.Any<CancellationToken>());
            _emails.SendAsync(Arg.Any<InvitationEmail>(), Arg.Any<CancellationToken>());
        });
        await _provisioner.DidNotReceiveWithAnyArgs().DeleteRealmAsync(default!, default);
        await _repository.DidNotReceiveWithAnyArgs().RemoveProvisioningAsync(default, default);
    }

    [Fact]
    public async Task Create_TheRealm_GetsTheSettingsAndTheClientTheOrganizationsAddresses()
    {
        await _sut.CreateAsync(Request());

        await _provisioner.Received(1).CreateRealmAsync(
            Arg.Is<EnterpriseRealmSpec>(s => s.RealmName == _tenant.RealmName && s.DisplayName == "Acme"
                && s.Settings == new EnterpriseRealmSettings(15, new RealmSessionSpec(900, 28800, 900))),
            Arg.Any<CancellationToken>());
        await _provisioner.Received(1).CreateAppClientAsync(_tenant.RealmName!,
            Arg.Is<AppClientSpec>(c => c.ClientId == "project-tracker-app"
                && c.RedirectUris.SequenceEqual(new[] { "http://acme.localhost:5173/auth/callback" })
                && c.PostLogoutRedirectUris.SequenceEqual(new[] { "http://acme.localhost:5173/" })
                && c.WebOrigins.SequenceEqual(new[] { "http://acme.localhost:5173" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_TheFirstAdmin_IsANewUserOfTheRealm_InvitedWithALinkOnTheOrganizationsHost()
    {
        await _sut.CreateAsync(Request());

        await _users.Received(1).AddAsync(
            Arg.Is<UserDto>(u => u.Email == Email && u.RealmName == _tenant.RealmName && u.ExternalUserId == null),
            Arg.Any<CancellationToken>());
        await _memberships.Received(1).AddForTenantAsync(
            Arg.Is<UserTenantDto>(m => m.TenantId == _tenant.Id && m.Status == MembershipStatus.Pending), Arg.Any<CancellationToken>());
        await _invitations.Received(1).AddAsync(
            Arg.Is<InvitationDto>(i => i.Kind == InvitationKind.FirstAdmin && i.CreatedByUserId == _callerId && i.RoleName == AuthRoleNames.TenantAdmin),
            Email, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _emails.Received(1).SendAsync(
            Arg.Is<InvitationEmail>(e => e.AcceptUrl.StartsWith("http://acme.localhost:5173/invite/", StringComparison.Ordinal)),
            Arg.Any<CancellationToken>());
    }

    // ── Undo ──────────────────────────────────────────────────────

    [Fact]
    public async Task Create_RealmFails_UndoesEverything_NewestFirst_AndSendsNothing()
    {
        _provisioner.CreateRealmAsync(Arg.Any<EnterpriseRealmSpec>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult.Fail("no", 502, AuthErrorCodes.IdpError));

        var result = await _sut.CreateAsync(Request());

        result.ErrorCode.Should().Be(AuthErrorCodes.IdpError);
        ShouldHaveUndoneEverything();
        await _provisioner.DidNotReceiveWithAnyArgs().CreateAppClientAsync(default!, default!, default);
        await _emails.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
    }

    [Fact]
    public async Task Create_ClientFails_UndoesEverything()
    {
        _provisioner.CreateAppClientAsync(Arg.Any<string>(), Arg.Any<AppClientSpec>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult.Fail("no", 502, AuthErrorCodes.IdpError));

        (await _sut.CreateAsync(Request())).StatusCode.Should().Be(502);

        ShouldHaveUndoneEverything();
    }

    [Fact]
    public async Task Create_FirstAdminFails_UndoesEverything_AndSendsNothing()
    {
        _invitations.AddAsync(Arg.Any<InvitationDto>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<InvitationDto>.Fail("conflict", 409));

        (await _sut.CreateAsync(Request())).Success.Should().BeFalse();

        ShouldHaveUndoneEverything();
        await _grants.DidNotReceiveWithAnyArgs().PublishGrantedAsync(default!, default);
        await _emails.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
    }

    [Fact]
    public async Task Create_ActivateFails_UndoesEverything_AndPublishesNothing()
    {
        _repository.ActivateAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns(OperationResult.Fail("swept", 409));

        (await _sut.CreateAsync(Request())).StatusCode.Should().Be(409);

        ShouldHaveUndoneEverything();
        await _grants.DidNotReceiveWithAnyArgs().PublishGrantedAsync(default!, default);
        await _emails.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
    }

    [Fact]
    public async Task Create_AnUndoFails_TheNextStillRuns_AndTheOriginalFailureIsReturned()
    {
        _provisioner.CreateAppClientAsync(Arg.Any<string>(), Arg.Any<AppClientSpec>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult.Fail("client refused", 502, AuthErrorCodes.IdpError));
        _provisioner.DeleteRealmAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult.Fail("realm delete refused", 502, AuthErrorCodes.IdpError));

        var result = await _sut.CreateAsync(Request());

        result.Message.Should().Be("client refused");
        await _repository.Received(1).RemoveProvisioningAsync(_tenant.Id, CancellationToken.None);
    }

    [Fact]
    public async Task Create_AStepThrows_UndoesEverything_AndRethrows()
    {
        _provisioner.CreateAppClientAsync(Arg.Any<string>(), Arg.Any<AppClientSpec>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("down"));

        var act = () => _sut.CreateAsync(Request());

        await act.Should().ThrowAsync<HttpRequestException>();
        ShouldHaveUndoneEverything();
    }

    [Fact]
    public async Task Create_TheEmailFails_TheOrganizationStays()
    {
        _emails.SendAsync(Arg.Any<InvitationEmail>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("smtp"));

        var result = await _sut.CreateAsync(Request());

        result.StatusCode.Should().Be(201);
        result.Data!.FirstAdminInvitationSent.Should().BeFalse();
        await _repository.DidNotReceiveWithAnyArgs().RemoveProvisioningAsync(default, default);
    }

    // ── Creation options ──────────────────────────────────────────

    [Fact]
    public async Task GetCreationOptions_SystemAdminAndConfigured_Allowed_WithTheAddressPattern()
    {
        var result = await _sut.GetCreationOptionsAsync();

        result.Data.Should().Be(new EnterpriseCreationOptionsDto(true, null, "http://{slug}.localhost:5173"));
    }

    [Fact]
    public async Task GetCreationOptions_NotAllowed_SaysWhy()
    {
        GivenNotSystemAdmin();

        (await _sut.GetCreationOptionsAsync()).Data!.ReasonCode.Should().Be(AuthErrorCodes.SystemAdminRequired);

        _permissions.IsSystemAdminAsync(_callerId, Arg.Any<CancellationToken>()).Returns(true);
        _provisioner.IsConfigured.Returns(false);
        (await _sut.GetCreationOptionsAsync()).Data!.ReasonCode.Should().Be(AuthErrorCodes.EnterpriseNotConfigured);
    }

    // ── The first-admin invitation afterwards ─────────────────────

    [Fact]
    public async Task Resend_NotASystemAdmin_403()
    {
        GivenNotSystemAdmin();

        (await _sut.ResendFirstAdminInvitationAsync(_tenant.Id)).StatusCode.Should().Be(403);
    }

    // ── The creator, until a first admin joins (GU-69 part 3, D8) ─

    [Fact]
    public async Task FirstAdmin_TheCreator_BeforeAFirstAdminJoins_MayReadResendRevokeAndSeeTheRealm()
    {
        GivenNotSystemAdmin();
        GivenCreatedByCaller(firstAdminJoined: false);
        GivenActiveTenant();
        var invitation = GivenFirstAdminInvitation(InvitationStatus.Pending);
        _invitations.ReissueAsync(_tenant.Id, invitation.Id, Arg.Any<string>(), Arg.Any<DateTime>(), _callerId, Arg.Any<CancellationToken>())
            .Returns(OperationResult.Ok());

        (await _sut.GetFirstAdminInvitationAsync(_tenant.Id)).Success.Should().BeTrue();
        (await _sut.GetRealmStatusAsync(_tenant.Id)).Success.Should().BeTrue();
        var resent = await _sut.ResendFirstAdminInvitationAsync(_tenant.Id);
        resent.Success.Should().BeTrue();
        resent.Data!.AcceptUrl.Should().StartWith("http://acme.localhost:5173/invite/");
    }

    [Fact]
    public async Task FirstAdmin_TheCreator_AfterAFirstAdminJoined_403()
    {
        GivenNotSystemAdmin();
        GivenCreatedByCaller(firstAdminJoined: true);
        GivenActiveTenant();
        GivenFirstAdminInvitation(InvitationStatus.Accepted);

        (await _sut.GetFirstAdminInvitationAsync(_tenant.Id)).StatusCode.Should().Be(403);
        (await _sut.ResendFirstAdminInvitationAsync(_tenant.Id)).StatusCode.Should().Be(403);
        (await _sut.RevokeFirstAdminInvitationAsync(_tenant.Id)).StatusCode.Should().Be(403);
        (await _sut.CreateFirstAdminInvitationAsync(_tenant.Id, "next@acme.example")).StatusCode.Should().Be(403);
        (await _sut.GetRealmStatusAsync(_tenant.Id)).StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task FirstAdmin_SomeoneElse_403_AndTheCreatorIsCheckedForThatOrganization()
    {
        GivenNotSystemAdmin();
        GivenActiveTenant();

        (await _sut.GetFirstAdminInvitationAsync(_tenant.Id)).StatusCode.Should().Be(403);
        await _repository.Received().IsCreatedByAsync(_tenant.Id, _callerId.ToString(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListCreatedByMe_TheCallersOrganizations_WithTheirAddressAndFirstAdminInvitation()
    {
        GivenNotSystemAdmin();
        _repository.ListCreatedByAsync(_callerId.ToString(), Arg.Any<CancellationToken>()).Returns([_tenant with { IsActive = true }]);
        var invitation = GivenFirstAdminInvitation(InvitationStatus.Pending);

        var result = await _sut.ListCreatedByMeAsync();

        result.Data.Should().ContainSingle().Which.Should().Be(
            new CreatedEnterpriseOrganizationDto(_tenant.Id, _tenant.Name, _tenant.Slug, "http://acme.localhost:5173", invitation));
    }

    [Fact]
    public async Task ListCreatedByMe_NotSignedIn_401()
    {
        _currentUser.UserId.Returns(Guid.Empty);

        (await _sut.ListCreatedByMeAsync()).StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task Resend_Pending_ReissuesAndSendsOnTheOrganizationsHost()
    {
        GivenActiveTenant();
        var invitation = GivenFirstAdminInvitation(InvitationStatus.Pending);
        _invitations.ReissueAsync(_tenant.Id, invitation.Id, Arg.Any<string>(), Arg.Any<DateTime>(), _callerId, Arg.Any<CancellationToken>())
            .Returns(OperationResult.Ok());

        var result = await _sut.ResendFirstAdminInvitationAsync(_tenant.Id);

        result.Success.Should().BeTrue();
        await _emails.Received(1).SendAsync(
            Arg.Is<InvitationEmail>(e => e.AcceptUrl.StartsWith("http://acme.localhost:5173/invite/", StringComparison.Ordinal)),
            Arg.Any<CancellationToken>());
        // The resender gets the new link (GU-69 part 3)
        await _emails.Received(1).SendAsync(
            Arg.Is<InvitationEmail>(e => e.AcceptUrl == result.Data!.AcceptUrl), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Resend_Accepted_409()
    {
        GivenActiveTenant();
        GivenFirstAdminInvitation(InvitationStatus.Accepted);

        (await _sut.ResendFirstAdminInvitationAsync(_tenant.Id)).StatusCode.Should().Be(409);
    }

    [Fact]
    public async Task Revoke_Pending_RevokesAndEndsThePendingMembership()
    {
        var invitation = GivenFirstAdminInvitation(InvitationStatus.Pending);
        _invitations.RevokeAsync(_tenant.Id, invitation.Id, _callerId, Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        _memberships.DeactivateMembershipAsync(invitation.UserId, _tenant.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Ok([]));

        (await _sut.RevokeFirstAdminInvitationAsync(_tenant.Id)).Success.Should().BeTrue();

        await _memberships.Received(1).DeactivateMembershipAsync(invitation.UserId, _tenant.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateFirstAdminInvitation_TheOrganizationHasAnAdmin_409()
    {
        GivenActiveTenant();
        _repository.HasActiveMemberAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns(true);

        (await _sut.CreateFirstAdminInvitationAsync(_tenant.Id, "next@acme.example")).StatusCode.Should().Be(409);
    }

    [Fact]
    public async Task CreateFirstAdminInvitation_NoAdmin_InvitesANewPendingUser()
    {
        GivenActiveTenant();

        var result = await _sut.CreateFirstAdminInvitationAsync(_tenant.Id, "next@acme.example");

        result.StatusCode.Should().Be(201);
        await _users.Received(1).AddAsync(
            Arg.Is<UserDto>(u => u.Email == "next@acme.example" && u.RealmName == _tenant.RealmName), Arg.Any<CancellationToken>());
        result.Data!.AcceptUrl.Should().StartWith("http://acme.localhost:5173/invite/");
        await _emails.Received(1).SendAsync(
            Arg.Is<InvitationEmail>(e => e.AcceptUrl == result.Data.AcceptUrl), Arg.Any<CancellationToken>());
    }

    // ── Helpers ───────────────────────────────────────────────────

    private void ShouldHaveUndoneEverything()
    {
        Received.InOrder(() =>
        {
            _provisioner.DeleteRealmAsync(_tenant.RealmName!, CancellationToken.None);
            _repository.RemoveProvisioningAsync(_tenant.Id, CancellationToken.None);
        });
    }

    private void GivenNotSystemAdmin() => _permissions.IsSystemAdminAsync(_callerId, Arg.Any<CancellationToken>()).Returns(false);

    private void GivenCreatedByCaller(bool firstAdminJoined)
    {
        _repository.IsCreatedByAsync(_tenant.Id, _callerId.ToString(), Arg.Any<CancellationToken>()).Returns(true);
        _repository.HasAcceptedFirstAdminAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns(firstAdminJoined);
    }

    private void GivenCallerAccount(bool emailVerified, string? realmName = null)
    {
        _users.GetByIdAsync(_callerId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<UserDto>.Ok(new UserDto(_callerId, "kc-caller", "me@example.com", "Me", true, RealmName: realmName)));
        _idpAdmin.FindUserByEmailAsync(SharedRealm, "me@example.com", Arg.Any<CancellationToken>())
            .Returns(OperationResult<IdentityProviderUserDto?>.Ok(new IdentityProviderUserDto("kc-caller", "me@example.com", emailVerified)));
    }

    private void GivenActiveTenant()
        => _repository.GetAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<TenantDto>.Ok(_tenant with { IsActive = true }));

    private InvitationDto GivenFirstAdminInvitation(InvitationStatus status)
    {
        var invitation = new InvitationDto(Guid.NewGuid(), _tenant.Id, Email, Guid.NewGuid(), AuthRoleNames.TenantAdmin, Guid.NewGuid(),
            _callerId, DateTime.UtcNow.AddDays(1), status, null, null, null, DateTime.UtcNow, InvitationKind.FirstAdmin);
        _repository.GetFirstAdminInvitationAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<InvitationDto>.Ok(invitation));
        return invitation;
    }

    private void GivenSetting(string key, string value)
        => _settings.GetAsync<string>(key, Arg.Any<CancellationToken>()).Returns(OperationResult<string>.Ok(value));

    private void GivenSetting(string key, int value)
        => _settings.GetAsync<int>(key, Arg.Any<CancellationToken>()).Returns(OperationResult<int>.Ok(value));
}
