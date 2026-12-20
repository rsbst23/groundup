using FluentAssertions;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Events;
using GroundUp.Auth.Services.Identity;
using GroundUp.Auth.Services.Membership;
using GroundUp.Core.Results;
using GroundUp.Events;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Identity;

/// <summary>
/// GU-68 Requirements 2.4-2.6: finding or creating the user at sign-in, and claiming pending users; GU-69 part 2:
/// every step in the sign-in's realm only.
/// </summary>
public sealed class SignInUserResolverTests
{
    private const string Sub = "kc-sub-1";
    private const string Email = "ana@example.com";
    private const string Realm = "org-1";

    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly IEventBus _eventBus = Substitute.For<IEventBus>();
    private readonly SignInUserResolver _sut;

    public SignInUserResolverTests()
    {
        _users.GetByExternalUserIdAsync(Sub, Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(OperationResult<UserDto>.NotFound());
        _users.GetUnlinkedByEmailAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(OperationResult<List<UserDto>>.Ok([]));
        // Invited pending users are shared-realm users unless a test says otherwise (GU-69)
        _users.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(ci => OperationResult<UserDto>.Ok(new UserDto(ci.ArgAt<Guid>(0), null, Email, Email, IsActive: true)));
        _users.AddAsync(Arg.Any<UserDto>(), Arg.Any<CancellationToken>())
            .Returns(ci => OperationResult<UserDto>.Ok(ci.ArgAt<UserDto>(0) with { Id = Guid.NewGuid() }));

        _sut = new SignInUserResolver(
            _users,
            new ScopeAccessRevoker(Substitute.For<ITokenRevocationStore>(), new MemoryCache(new MemoryCacheOptions()),
                NullLogger<ScopeAccessRevoker>.Instance, _eventBus),
            NullLogger<SignInUserResolver>.Instance);
    }

    [Fact]
    public async Task ResolveAsync_KnownIdentity_ReturnsThatUser()
    {
        var known = GivenKnownUser();

        var user = await _sut.ResolveAsync(Info(verified: true), realmName: null);

        user.Should().Be(known);
        await _users.DidNotReceiveWithAnyArgs().GetUnlinkedByEmailAsync(default!, default, default);
        await _users.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task ResolveAsync_KnownIdentityAcceptingAnotherUsersInvitation_MergesThePendingUser()
    {
        var known = GivenKnownUser();
        var pendingId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        _users.MergePendingUserAsync(pendingId, known.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<Guid>>.Ok([tenantId]));

        var user = await _sut.ResolveAsync(Info(), realmName: null, invitedPendingUserId: pendingId);

        user.Should().Be(known);
        await _users.Received(1).MergePendingUserAsync(pendingId, known.Id, Arg.Any<CancellationToken>());
        await _eventBus.Received(1).PublishAsync(
            Arg.Is<PendingUserMerged>(e => e.FromUserId == pendingId && e.ToUserId == known.Id),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResolveAsync_KnownIdentityIsTheInvitedUser_NoMerge()
    {
        var known = GivenKnownUser();

        await _sut.ResolveAsync(Info(), realmName: null, invitedPendingUserId: known.Id);

        await _users.DidNotReceiveWithAnyArgs().MergePendingUserAsync(default, default, default);
    }

    [Fact]
    public async Task ResolveAsync_InvitationClaim_LinksThePendingUserEvenWithoutVerifiedEmail()
    {
        var pendingId = Guid.NewGuid();
        var linked = new UserDto(pendingId, Sub, Email, "Ana", true);
        _users.LinkIdentityAsync(pendingId, Sub, "Ana", Arg.Any<CancellationToken>()).Returns(OperationResult<UserDto>.Ok(linked));

        var user = await _sut.ResolveAsync(Info(verified: false), realmName: null, invitedPendingUserId: pendingId);

        user.Should().Be(linked);
        await _users.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task ResolveAsync_InvitationClaimLostToAConcurrentSignInOfTheSameIdentity_ReturnsThatUser()
    {
        var pendingId = Guid.NewGuid();
        var linkedByTheOtherRequest = new UserDto(pendingId, Sub, Email, "Ana", true);
        _users.LinkIdentityAsync(pendingId, Sub, Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<UserDto>.Fail("already linked", 409));
        _users.GetByExternalUserIdAsync(Sub, Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<UserDto>.NotFound(), OperationResult<UserDto>.Ok(linkedByTheOtherRequest));

        var user = await _sut.ResolveAsync(Info(), realmName: null, invitedPendingUserId: pendingId);

        user.Should().Be(linkedByTheOtherRequest);
    }

    [Fact]
    public async Task ResolveAsync_VerifiedEmailMatchingOnePendingUser_LinksIt()
    {
        var pending = new UserDto(Guid.NewGuid(), null, Email, Email, true);
        _users.GetUnlinkedByEmailAsync(Email, null, Arg.Any<CancellationToken>()).Returns(OperationResult<List<UserDto>>.Ok([pending]));
        _users.LinkIdentityAsync(pending.Id, Sub, "Ana", Arg.Any<CancellationToken>())
            .Returns(OperationResult<UserDto>.Ok(pending with { ExternalUserId = Sub, DisplayName = "Ana" }));

        var user = await _sut.ResolveAsync(Info(verified: true), realmName: null);

        user.Id.Should().Be(pending.Id);
        await _users.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task ResolveAsync_UnverifiedEmail_DoesNotClaimAPendingUser()
    {
        var pending = new UserDto(Guid.NewGuid(), null, Email, Email, true);
        _users.GetUnlinkedByEmailAsync(Email, null, Arg.Any<CancellationToken>()).Returns(OperationResult<List<UserDto>>.Ok([pending]));

        var user = await _sut.ResolveAsync(Info(verified: false), realmName: null);

        user.Id.Should().NotBe(pending.Id);
        await _users.DidNotReceiveWithAnyArgs().LinkIdentityAsync(default, default!, default, default);
        await _users.Received(1).AddAsync(Arg.Is<UserDto>(u => u.ExternalUserId == Sub && u.Email == Email), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResolveAsync_VerifiedEmailMatchingSeveralPendingUsers_ClaimsNone()
    {
        _users.GetUnlinkedByEmailAsync(Email, null, Arg.Any<CancellationToken>()).Returns(OperationResult<List<UserDto>>.Ok(
        [
            new UserDto(Guid.NewGuid(), null, Email, Email, true),
            new UserDto(Guid.NewGuid(), null, Email, Email, true)
        ]));

        await _sut.ResolveAsync(Info(verified: true), realmName: null);

        await _users.DidNotReceiveWithAnyArgs().LinkIdentityAsync(default, default!, default, default);
        await _users.Received(1).AddAsync(Arg.Any<UserDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResolveAsync_ConcurrentFirstSignIn_ReReadsTheUserCreatedByTheOtherRequest()
    {
        var createdElsewhere = new UserDto(Guid.NewGuid(), Sub, Email, "Ana", true);
        _users.AddAsync(Arg.Any<UserDto>(), Arg.Any<CancellationToken>()).Returns(OperationResult<UserDto>.Fail("exists", 409));
        _users.GetByExternalUserIdAsync(Sub, Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<UserDto>.NotFound(), OperationResult<UserDto>.Ok(createdElsewhere));

        var user = await _sut.ResolveAsync(Info(), realmName: null);

        user.Should().Be(createdElsewhere);
    }

    [Fact]
    public async Task ResolveAsync_VerifiedEmail_SearchesTheSharedRealmOnly()
    {
        await _sut.ResolveAsync(Info(verified: true), realmName: null);

        await _users.Received(1).GetUnlinkedByEmailAsync(Email, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResolveAsync_InvitedPendingUserOfAnotherRealm_IsNotClaimed()
    {
        // An enterprise organization's pending first admin (GU-69) must not be claimed through the shared realm
        var pendingId = Guid.NewGuid();
        _users.GetByIdAsync(pendingId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<UserDto>.Ok(new UserDto(pendingId, null, Email, Email, true, RealmName: "org-1")));

        var user = await _sut.ResolveAsync(Info(verified: true), realmName: null, invitedPendingUserId: pendingId);

        await _users.DidNotReceive().LinkIdentityAsync(pendingId, Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
        user.Id.Should().NotBe(pendingId);
        user.RealmName.Should().BeNull();
    }

    [Fact]
    public async Task ResolveAsync_KnownIdentityWithInvitedPendingUserOfAnotherRealm_DoesNotMerge()
    {
        var known = GivenKnownUser();
        var pendingId = Guid.NewGuid();
        _users.GetByIdAsync(pendingId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<UserDto>.Ok(new UserDto(pendingId, null, Email, Email, true, RealmName: "org-1")));

        var user = await _sut.ResolveAsync(Info(), realmName: null, invitedPendingUserId: pendingId);

        user.Should().Be(known);
        await _users.DidNotReceiveWithAnyArgs().MergePendingUserAsync(default, default, default);
    }

    [Fact]
    public async Task ResolveAsync_EnterpriseRealm_LooksUpAndCreatesInThatRealmOnly()
    {
        var user = await _sut.ResolveAsync(Info(verified: true), realmName: Realm);

        await _users.Received(1).GetByExternalUserIdAsync(Sub, Realm, Arg.Any<CancellationToken>());
        await _users.Received(1).GetUnlinkedByEmailAsync(Email, Realm, Arg.Any<CancellationToken>());
        await _users.DidNotReceive().GetByExternalUserIdAsync(Sub, null, Arg.Any<CancellationToken>());
        user.RealmName.Should().Be(Realm);
    }

    [Fact]
    public async Task ResolveAsync_SameSubKnownInAnotherRealm_CreatesASeparateUser()
    {
        // A person is a realm and a sub (GU-69 part 2): the enterprise realm's user is not the shared realm's
        _users.GetByExternalUserIdAsync(Sub, Realm, Arg.Any<CancellationToken>())
            .Returns(OperationResult<UserDto>.Ok(new UserDto(Guid.NewGuid(), Sub, Email, "Ana", true, RealmName: Realm)));
        _users.GetByExternalUserIdAsync(Sub, null, Arg.Any<CancellationToken>()).Returns(OperationResult<UserDto>.NotFound());

        var user = await _sut.ResolveAsync(Info(), realmName: null);

        user.RealmName.Should().BeNull();
        await _users.Received(1).AddAsync(Arg.Is<UserDto>(u => u.ExternalUserId == Sub && u.RealmName == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResolveAsync_EnterpriseSignInWithInvitedPendingUserOfThatRealm_ClaimsIt()
    {
        var pendingId = Guid.NewGuid();
        _users.GetByIdAsync(pendingId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<UserDto>.Ok(new UserDto(pendingId, null, Email, Email, true, RealmName: Realm)));
        var linked = new UserDto(pendingId, Sub, Email, "Ana", true, RealmName: Realm);
        _users.LinkIdentityAsync(pendingId, Sub, "Ana", Arg.Any<CancellationToken>()).Returns(OperationResult<UserDto>.Ok(linked));

        var user = await _sut.ResolveAsync(Info(), realmName: Realm, invitedPendingUserId: pendingId);

        user.Should().Be(linked);
    }

    [Fact]
    public async Task ResolveAsync_EnterpriseSignInWithInvitedSharedRealmUser_IsNotClaimed()
    {
        var pendingId = Guid.NewGuid();

        var user = await _sut.ResolveAsync(Info(), realmName: Realm, invitedPendingUserId: pendingId);

        await _users.DidNotReceive().LinkIdentityAsync(pendingId, Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
        user.RealmName.Should().Be(Realm);
    }

    [Fact]
    public async Task FindAsync_NoMatch_ReturnsNullAndCreatesNothing()
    {
        var user = await _sut.FindAsync(Info(verified: true), Realm);

        user.Should().BeNull();
        await _users.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task FindAsync_KnownIdentity_ReturnsIt()
    {
        var known = new UserDto(Guid.NewGuid(), Sub, Email, "Ana", true, RealmName: Realm);
        _users.GetByExternalUserIdAsync(Sub, Realm, Arg.Any<CancellationToken>()).Returns(OperationResult<UserDto>.Ok(known));

        var user = await _sut.FindAsync(Info(), Realm);

        user.Should().Be(known);
    }

    private UserDto GivenKnownUser()
    {
        var known = new UserDto(Guid.NewGuid(), Sub, Email, "Ana", true);
        _users.GetByExternalUserIdAsync(Sub, Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(OperationResult<UserDto>.Ok(known));
        return known;
    }

    private static ExternalUserInfo Info(bool verified = false)
        => new(Sub, Email, "Ana", new Dictionary<string, string> { ["email_verified"] = verified ? "true" : "false" });
}
