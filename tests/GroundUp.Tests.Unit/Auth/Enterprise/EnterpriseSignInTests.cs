using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Enterprise;
using GroundUp.Auth.Services.Roles;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Enterprise;

/// <summary>
/// GU-69 part 2, Requirements 3 and 4 (design §5): who gets in on an enterprise organization's host, by their
/// membership there, a pending invitation, and the organization's join policy.
/// </summary>
public sealed class EnterpriseSignInTests
{
    private const string Sub = "kc-ana";
    private const string Email = "ana@acme.example";
    private const string Realm = "org-1";

    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly IUserTenantRepository _memberships = Substitute.For<IUserTenantRepository>();
    private readonly IInvitationRepository _invitations = Substitute.For<IInvitationRepository>();
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IRoleGrantWriter _grants = Substitute.For<IRoleGrantWriter>();
    private readonly TenantDto _open = new(Guid.NewGuid(), "Acme", "acme", TenantType.Enterprise, OnboardingMode.InviteOnly, null, Realm, true);
    private readonly UserDto _ana = new(Guid.NewGuid(), Sub, Email, "Ana", true, RealmName: Realm);
    private readonly EnterpriseSignIn _sut;
    private FlowResult? _sessionCheck;

    public EnterpriseSignInTests()
    {
        _users.GetByExternalUserIdAsync(Sub, Realm, Arg.Any<CancellationToken>()).Returns(OperationResult<UserDto>.NotFound());
        _users.GetUnlinkedByEmailAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(OperationResult<List<UserDto>>.Ok([]));
        _users.AddAsync(Arg.Any<UserDto>(), Arg.Any<CancellationToken>())
            .Returns(ci => OperationResult<UserDto>.Ok(ci.ArgAt<UserDto>(0) with { Id = Guid.NewGuid() }));
        _memberships.GetAllMembershipsForUserAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult<List<UserTenantDto>>.Ok([]));
        _memberships.AddAsync(Arg.Any<UserTenantDto>(), Arg.Any<CancellationToken>())
            .Returns(ci => OperationResult<UserTenantDto>.Ok(ci.ArgAt<UserTenantDto>(0)));
        _memberships.ReactivateMembershipAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        _tenants.GetDefaultRoleIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult<Guid?>.Ok(null));
        _unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(async ci =>
            {
                await ci.Arg<Func<CancellationToken, Task>>()(CancellationToken.None);
                return OperationResult.Ok();
            });

        _grants.RemoveBySourceAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<RoleAssignmentSource>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult.Ok());
        _sut = FlowHandlerTestDoubles.EnterpriseSignIn(
            _users, _memberships, _invitations, FlowHandlerTestDoubles.DefaultRoleAssigner(_tenants), unitOfWork: _unitOfWork,
            roleGrantWriter: _grants);
    }

    [Fact]
    public async Task Join_ActiveMember_IsIn_AndNothingIsWritten()
    {
        GivenKnown(MembershipStatus.Active);

        var join = await JoinAsync(_open);

        join.User.Should().Be(_ana);
        join.Refusal.Should().BeNull();
        await NothingWrittenAsync();
    }

    [Theory]
    [InlineData(JoinPolicy.Open)]
    [InlineData(JoinPolicy.PreRegisteredOnly)]
    public async Task Join_RemovedMember_IsRefused_WhateverThePolicy(JoinPolicy policy)
    {
        GivenKnown(MembershipStatus.Inactive);

        var join = await JoinAsync(_open with { JoinPolicy = policy });

        join.Refusal!.ErrorCode.Should().Be(AuthErrorCodes.AccessRemoved);
        join.Refusal.HttpStatus.Should().Be(403);
        await NothingWrittenAsync();
    }

    [Fact]
    public async Task Join_PreRegisteredOnly_SomeoneUnknown_IsRefused_AndNoUserIsCreated()
    {
        var join = await JoinAsync(_open with { JoinPolicy = JoinPolicy.PreRegisteredOnly });

        join.Refusal!.ErrorCode.Should().Be(AuthErrorCodes.InvitationRequired);
        await _users.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await NothingWrittenAsync();
    }

    [Fact]
    public async Task Join_PreRegisteredOnly_AKnownUserWithoutAMembership_IsRefused()
    {
        GivenKnown(status: null);

        var join = await JoinAsync(_open with { JoinPolicy = JoinPolicy.PreRegisteredOnly });

        join.Refusal!.ErrorCode.Should().Be(AuthErrorCodes.InvitationRequired);
        await NothingWrittenAsync();
    }

    [Fact]
    public async Task Join_Open_SomeoneUnknown_IsCreatedInTheRealm_AndJoinsWithTheDefaultRole()
    {
        var join = await JoinAsync(_open);

        join.Refusal.Should().BeNull();
        join.User!.RealmName.Should().Be(Realm);
        await _users.Received(1).AddAsync(Arg.Is<UserDto>(u => u.ExternalUserId == Sub && u.RealmName == Realm), Arg.Any<CancellationToken>());
        await _memberships.Received(1).AddAsync(
            Arg.Is<UserTenantDto>(m => m.TenantId == _open.Id && m.Status == MembershipStatus.Active), Arg.Any<CancellationToken>());
        await _tenants.Received(1).GetDefaultRoleIdAsync(_open.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Join_Open_SessionCapReached_IsRefused_AndNothingIsWritten()
    {
        _sessionCheck = FlowResult.Error(ErrorCodesReauth, "Session too old", 401);

        var join = await JoinAsync(_open);

        join.Refusal!.ErrorCode.Should().Be(ErrorCodesReauth);
        await _users.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await NothingWrittenAsync();
    }

    [Fact]
    public async Task Join_Open_ASecondFirstSignInAtTheSameTime_UsesTheMembershipTheOtherMade()
    {
        GivenKnown(status: null);
        _memberships.AddAsync(Arg.Any<UserTenantDto>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<UserTenantDto>.Fail("exists", 409));
        _memberships.GetAllMembershipsForUserAsync(_ana.Id, Arg.Any<CancellationToken>()).Returns(
            OperationResult<List<UserTenantDto>>.Ok([]),
            OperationResult<List<UserTenantDto>>.Ok([Membership(MembershipStatus.Active)]));

        var join = await JoinAsync(_open);

        join.Refusal.Should().BeNull();
        join.User.Should().Be(_ana);
    }

    [Theory]
    [InlineData(JoinPolicy.Open)]
    [InlineData(JoinPolicy.PreRegisteredOnly)]
    public async Task Join_PendingInvitation_IsAcceptedWithItsRole_WhateverThePolicy(JoinPolicy policy)
    {
        GivenKnown(MembershipStatus.Pending);
        var invitation = new InvitationDto(Guid.NewGuid(), _open.Id, Email, Guid.NewGuid(), "Editor", _ana.Id, Guid.NewGuid(),
            DateTime.UtcNow.AddDays(1), InvitationStatus.Pending, null, null, null, DateTime.UtcNow, InvitationKind.FirstAdmin);
        _invitations.GetPendingForUserAsync(_ana.Id, _open.Id, Arg.Any<CancellationToken>()).Returns(invitation);
        _invitations.TryAcceptAsync(invitation.Id, _ana.Id, Arg.Any<CancellationToken>()).Returns(true);

        var join = await JoinAsync(_open with { JoinPolicy = policy });

        join.Refusal.Should().BeNull();
        join.User.Should().Be(_ana);
        await _invitations.Received(1).TryAcceptAsync(invitation.Id, _ana.Id, Arg.Any<CancellationToken>());
        await _memberships.Received(1).ReactivateMembershipAsync(_ana.Id, _open.Id, Arg.Any<CancellationToken>());
        await _tenants.DidNotReceiveWithAnyArgs().GetDefaultRoleIdAsync(default, default);
    }

    [Fact]
    public async Task Join_Open_PendingMembershipWhoseInvitationExpired_DropsTheInvitationsRole_AndJoinsThroughTheSameRow()
    {
        GivenKnown(MembershipStatus.Pending);

        var join = await JoinAsync(_open);

        join.Refusal.Should().BeNull();
        Received.InOrder(() =>
        {
            _grants.RemoveBySourceAsync(_ana.Id, _open.Id, RoleAssignmentSource.Invitation, Arg.Any<CancellationToken>());
            _memberships.ReactivateMembershipAsync(_ana.Id, _open.Id, Arg.Any<CancellationToken>());
        });
        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await _tenants.Received(1).GetDefaultRoleIdAsync(_open.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Join_Open_ExpiredInvitationsRoleCannotBeRemoved_FailsWithoutJoining()
    {
        GivenKnown(MembershipStatus.Pending);
        _grants.RemoveBySourceAsync(_ana.Id, _open.Id, RoleAssignmentSource.Invitation, Arg.Any<CancellationToken>())
            .Returns(OperationResult.Fail("db down", 500));

        var join = await JoinAsync(_open);

        join.User.Should().BeNull();
        join.Refusal!.ErrorCode.Should().Be("AUTO_JOIN_FAILED");
        await _memberships.DidNotReceiveWithAnyArgs().ReactivateMembershipAsync(default, default, default);
    }

    [Fact]
    public async Task Join_Open_NewMember_RemovesNoRoles()
    {
        GivenKnown(null);

        (await JoinAsync(_open)).Refusal.Should().BeNull();

        await _grants.DidNotReceiveWithAnyArgs().RemoveBySourceAsync(default, default, default, default);
    }

    private const string ErrorCodesReauth = "REAUTH_REQUIRED";

    private Task<EnterpriseJoin> JoinAsync(TenantDto tenant)
        => _sut.JoinAsync(new ExternalUserInfo(Sub, Email, "Ana", new Dictionary<string, string> { ["email_verified"] = "true" }),
            tenant, () => Task.FromResult(_sessionCheck));

    private void GivenKnown(MembershipStatus? status)
    {
        _users.GetByExternalUserIdAsync(Sub, Realm, Arg.Any<CancellationToken>()).Returns(OperationResult<UserDto>.Ok(_ana));
        _memberships.GetAllMembershipsForUserAsync(_ana.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserTenantDto>>.Ok(status is { } s ? [Membership(s)] : []));
    }

    private UserTenantDto Membership(MembershipStatus status) => new(Guid.NewGuid(), _ana.Id, _open.Id, Sub, status);

    private async Task NothingWrittenAsync()
    {
        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await _memberships.DidNotReceiveWithAnyArgs().ReactivateMembershipAsync(default, default, default);
    }
}
