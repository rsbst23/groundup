using FluentAssertions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Authorization;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Core.Security;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary><see cref="RecordAccessResolver"/> (GU-40, D12): pair keys, the feature, the policies, failing closed.</summary>
public sealed class RecordAccessResolverTests
{
    private const string Key = "issues.read";
    private readonly ICurrentUser _user = Substitute.For<ICurrentUser>();
    private readonly RecordAccessScope _accessScope = new();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly IPolicyRepository _policies = Substitute.For<IPolicyRepository>();
    private readonly IScopeChainService _chains = Substitute.For<IScopeChainService>();
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly PermissionCacheVersions _versions = new();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly ScopeRef _tenant = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly ScopeRef _project = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly ScopeRef _other = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly Guid _developer = Guid.NewGuid();
    private readonly Guid _issueWorker = Guid.NewGuid();
    private readonly Guid _noAccess = Guid.NewGuid();

    public RecordAccessResolverTests()
    {
        _user.UserId.Returns(_userId);
        _chains.GetChainAsync(_project, Arg.Any<CancellationToken>()).Returns(Chain(_project, _tenant));
        _chains.GetChainAsync(_other, Arg.Any<CancellationToken>()).Returns(Chain(_other, _tenant));
        _policies.GetPolicyIdsForPermissionAsync(Key, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<PermissionPolicyIdsDto>.Ok(new PermissionPolicyIdsDto([_issueWorker], [_noAccess])));
    }

    private RecordAccessResolver Resolver() => new(
        _user, _accessScope, _permissions, _policies, _chains, _cache, _versions,
        Options.Create(new AuthOptions { PermissionCacheTtlMinutes = 15 }));

    private static ScopeChain Chain(ScopeRef scope, ScopeRef parent) => new(
    [
        new ScopeNode(scope, "Project", "Project", parent),
        new ScopeNode(parent, "Tenant", "Tenant", null),
    ]);

    private void Holds(Guid userId, ScopeRef scope, bool feature, params Guid[] roles)
    {
        _permissions.HasPermissionAtScopeAsync(userId, Key, scope, Arg.Any<CancellationToken>()).Returns(feature);
        _permissions.GetRoleIdsAtScopeAsync(userId, scope, Arg.Any<CancellationToken>()).Returns(roles);
    }

    [Fact]
    public async Task Resolve_TheCurrentUser_GetsTheFeatureThePairKeysOfTheirRolesAndThePolicies()
    {
        Holds(_userId, _project, true, _developer);

        var access = await Resolver().ResolveAsync(Key, [_project]);

        access.For(_project).Should().BeEquivalentTo(new ScopeAccess(_project, true, [AccessPairKey.Of(_project.ScopeId, _developer)]));
        access.AllowingPolicies.Should().Equal(_issueWorker);
        access.DenyingPolicies.Should().Equal(_noAccess);
        await _policies.Received(1).GetPolicyIdsForPermissionAsync(
            Key, Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { _project.ScopeId, _tenant.ScopeId })), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Resolve_RolesAtTwoScopes_GiveEachScopeItsOwnKeys()
    {
        Holds(_userId, _project, true, _developer);
        Holds(_userId, _other, false, _developer);

        var access = await Resolver().ResolveAsync(Key, [_project, _other]);

        access.For(_project).PairKeys.Should().Equal(AccessPairKey.Of(_project.ScopeId, _developer));
        access.For(_other).PairKeys.Should().Equal(AccessPairKey.Of(_other.ScopeId, _developer));
        access.For(_other).FeatureHeld.Should().BeFalse();
    }

    [Fact]
    public async Task Resolve_AGivenUser_OrAnAsUserBlock_IsUsedInsteadOfTheCurrentUser()
    {
        var given = Guid.NewGuid();
        var blockUser = Guid.NewGuid();
        Holds(given, _project, true, _developer);
        Holds(blockUser, _project, true);

        (await Resolver().ResolveAsync(Key, [_project], given)).For(_project).PairKeys.Should().ContainSingle();
        using (_accessScope.AsUser(blockUser))
        {
            (await Resolver().ResolveAsync(Key, [_project])).For(_project).FeatureHeld.Should().BeTrue();
        }

        await _permissions.Received().GetRoleIdsAtScopeAsync(blockUser, _project, Arg.Any<CancellationToken>());
        await _permissions.DidNotReceive().GetRoleIdsAtScopeAsync(_userId, Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Resolve_NoUser_IsNothing_WithoutReadingAnything()
    {
        _user.UserId.Returns(Guid.Empty);

        var access = await Resolver().ResolveAsync(Key, [_project]);

        access.Should().BeEquivalentTo(RecordAccess.None([_project]));
        await _policies.DidNotReceiveWithAnyArgs().GetPolicyIdsForPermissionAsync(default!, default!, default);
    }

    [Fact]
    public async Task Resolve_PoliciesThatCannotBeRead_OrAnUnknownScope_FailClosed()
    {
        Holds(_userId, _project, true, _developer);
        Holds(_userId, _other, true, _developer);
        _policies.GetPolicyIdsForPermissionAsync(Key, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<PermissionPolicyIdsDto>.Fail("down", 500));
        var unknown = new ScopeRef(Guid.NewGuid(), Guid.NewGuid());

        var access = await Resolver().ResolveAsync(Key, [_project, unknown]);

        access.For(_project).Should().BeEquivalentTo(ScopeAccess.Failed(_project), "marked unreadable, so nothing may be added to it");
        access.For(unknown).Should().BeEquivalentTo(ScopeAccess.Failed(unknown));
        access.AllowingPolicies.Should().BeEmpty();
    }

    [Fact]
    public async Task Resolve_ThePolicies_AreCachedUntilAChainScopesVersionMoves()
    {
        Holds(_userId, _project, true, _developer);

        await Resolver().ResolveAsync(Key, [_project]);
        await Resolver().ResolveAsync(Key, [_project]);
        await _policies.Received(1).GetPolicyIdsForPermissionAsync(Key, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());

        _versions.Bump(_tenant.ScopeId);
        await Resolver().ResolveAsync(Key, [_project]);
        await _policies.Received(2).GetPolicyIdsForPermissionAsync(Key, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Resolve_Twice_InOneRequest_AsksThePermissionServiceOnce()
    {
        Holds(_userId, _project, true, _developer);
        var resolver = Resolver();

        await resolver.ResolveAsync(Key, [_project]);
        await resolver.ResolveAsync(Key, [_project]);

        await _permissions.Received(1).GetRoleIdsAtScopeAsync(_userId, _project, Arg.Any<CancellationToken>());
    }
}
