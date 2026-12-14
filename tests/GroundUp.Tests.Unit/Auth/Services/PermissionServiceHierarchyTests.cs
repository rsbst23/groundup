using FluentAssertions;
using GroundUp.Auth.Services;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using NSubstitute;
using static GroundUp.Tests.Unit.Auth.TestHelpers.PermissionServiceKit;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// GU-103 Requirement 4 and GU-105 Requirement 5: <see cref="PermissionService.HasPermissionAtScopeAsync"/>
/// over a scope's counted scopes, its cache and versions, and the explanation read.
/// Acme is the parent of Acme West, which is the parent of Case Tenant; Case 1042 is a team in
/// Acme West (Team does not inherit roles).
/// </summary>
public sealed class PermissionServiceHierarchyTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid Acme = Guid.NewGuid();
    private static readonly Guid AcmeWest = Guid.NewGuid();
    private static readonly Guid CaseTenant = Guid.NewGuid();
    private static readonly Guid Case1042 = Guid.NewGuid();
    private const string Key = "settings.manage";

    private readonly PermissionServiceKit _kit = new(Acme);
    private readonly PermissionService _sut;

    public PermissionServiceHierarchyTests()
    {
        _kit.GivenChain(CaseTenant, AcmeWest, Acme);
        _kit.GivenChain(AcmeWest, Acme);
        _kit.GivenChain(Acme);
        _kit.GivenTeam(Case1042, AcmeWest, Acme);
        _sut = _kit.Create();
    }

    [Fact]
    public async Task ParentAllow_NothingInTheChildren_Inherits()
    {
        _kit.GivenGrants(UserId, Allow(Acme, Key));

        (await Check(CaseTenant)).Should().BeTrue();
    }

    [Fact]
    public async Task SystemAllow_CountsInEveryTenant()
    {
        _kit.GivenGrants(UserId, Allow(ScopeIds.System, Key));

        (await Check(CaseTenant)).Should().BeTrue("Tenant inherits roles, and so does the walk up to System");
    }

    [Fact]
    public async Task ParentTenantAdmin_AllowsTheChild()
    {
        _kit.GivenGrants(UserId, TenantAdmin(Acme));

        (await Check(AcmeWest)).Should().BeTrue();
    }

    [Fact]
    public async Task ParentTenantAdmin_ChildDeny_Refused()
    {
        _kit.GivenGrants(UserId, TenantAdmin(Acme), Deny(AcmeWest, Key, role: "Member"));

        (await Check(AcmeWest)).Should().BeFalse();
        (await Check(CaseTenant)).Should().BeFalse("the Deny in Acme West is in the case's chain");
        (await Check(Acme)).Should().BeTrue("the Deny in the child does not reach the parent");
    }

    [Fact]
    public async Task ParentDeny_ChildAllow_Refused()
    {
        _kit.GivenGrants(UserId, Deny(Acme, Key, role: "Member"), Allow(AcmeWest, Key));

        (await Check(AcmeWest)).Should().BeFalse();
    }

    [Fact]
    public async Task ChildAllow_DoesNotReachTheParent()
    {
        _kit.GivenGrants(UserId, Allow(AcmeWest, Key));

        (await Check(Acme)).Should().BeFalse();
        (await Check(AcmeWest)).Should().BeTrue();
    }

    [Fact]
    public async Task TenantAdmin_DoesNotCountInATeam()
    {
        _kit.GivenGrants(UserId, TenantAdmin(AcmeWest), Allow(Acme, Key));

        (await _sut.HasPermissionAtScopeAsync(UserId, Key, Team(Case1042))).Should().BeFalse(
            "Team does not inherit roles: only roles assigned at the team count there");
    }

    [Fact]
    public async Task TeamAssignment_CountsInTheTeamOnly()
    {
        _kit.GivenGrants(UserId, Allow(Case1042, Key));

        (await _sut.HasPermissionAtScopeAsync(UserId, Key, Team(Case1042))).Should().BeTrue();
        (await Check(AcmeWest)).Should().BeFalse();
    }

    [Fact]
    public async Task SystemAdmin_AllowedEverywhere_WithoutReadingGrants()
    {
        _kit.GivenSystemAdmin(UserId);
        _kit.GivenGrants(UserId, Deny(Acme, Key));

        (await Check(CaseTenant)).Should().BeTrue();
        (await _sut.HasPermissionAtScopeAsync(UserId, Key, Team(Case1042))).Should().BeTrue("D18: every scope, every level");
        await _kit.Chains.DidNotReceiveWithAnyArgs().GetChainAsync(default, default);
        await _kit.UserRoles.DidNotReceiveWithAnyArgs().GetScopedGrantsAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task UnknownScopeOrBrokenChain_Refused()
    {
        var unknown = Guid.NewGuid();
        _kit.GivenNoChain(unknown);
        _kit.GivenGrants(UserId, TenantAdmin(unknown));

        (await Check(unknown)).Should().BeFalse();
    }

    [Fact]
    public async Task NoUser_Refused()
    {
        (await _sut.HasPermissionAtScopeAsync(Guid.Empty, Key, Tenant(Acme))).Should().BeFalse();
    }

    [Fact]
    public async Task ReadsTheCountedScopesGrantsOnce_ThenUsesTheCache()
    {
        _kit.GivenGrants(UserId, Allow(Acme, Key));

        await Check(CaseTenant);
        await Check(CaseTenant);

        await _kit.UserRoles.Received(1).GetScopedGrantsAsync(
            UserId,
            Arg.Is<IReadOnlyCollection<Guid>>(t => t.SequenceEqual(new[] { CaseTenant, AcmeWest, Acme, ScopeIds.System })),
            Arg.Any<IReadOnlyCollection<GroundUp.Auth.Core.Dtos.ImplicitGrantCandidate>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Team_ReadsTheTeamGrantsOnly()
    {
        await _sut.HasPermissionAtScopeAsync(UserId, Key, Team(Case1042));

        await _kit.UserRoles.Received(1).GetScopedGrantsAsync(
            UserId,
            Arg.Is<IReadOnlyCollection<Guid>>(t => t.SequenceEqual(new[] { Case1042 })),
            Arg.Any<IReadOnlyCollection<GroundUp.Auth.Core.Dtos.ImplicitGrantCandidate>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ParentTenantBumped_Reloads()
    {
        _kit.GivenGrants(UserId, Allow(Acme, Key));
        (await Check(CaseTenant)).Should().BeTrue();

        _kit.GivenGrants(UserId, Deny(Acme, Key));
        _kit.Versions.Bump(Acme);

        (await Check(CaseTenant)).Should().BeFalse();
    }

    [Fact]
    public async Task OwnerAtSystemBumped_ReloadsATeamEntry()
    {
        // A role owned at System and assigned at the team: the team's counted scopes stop at
        // the team, but the entry stores every version of the full chain (design §5.5)
        _kit.GivenGrants(UserId, Allow(Case1042, Key));
        (await _sut.HasPermissionAtScopeAsync(UserId, Key, Team(Case1042))).Should().BeTrue();

        _kit.GivenGrants(UserId, Deny(Case1042, Key));
        _kit.Versions.Bump(ScopeIds.System);

        (await _sut.HasPermissionAtScopeAsync(UserId, Key, Team(Case1042))).Should().BeFalse();
    }

    [Fact]
    public async Task UserBumped_Reloads()
    {
        _kit.GivenGrants(UserId, TenantAdmin(Acme));
        (await Check(AcmeWest)).Should().BeTrue();

        _kit.GivenGrants(UserId);
        _kit.Versions.BumpUser(UserId);

        (await Check(AcmeWest)).Should().BeFalse();
    }

    [Fact]
    public async Task UnrelatedScopeBumped_UsesTheCache()
    {
        await Check(CaseTenant);
        _kit.Versions.Bump(Guid.NewGuid());
        await Check(CaseTenant);

        await _kit.UserRoles.Received(1).GetScopedGrantsAsync(UserId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<GroundUp.Auth.Core.Dtos.ImplicitGrantCandidate>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetEffectivePermissionsAsync_ReturnsChainAndGrantsFreshEachTime()
    {
        _kit.GivenGrants(UserId, TenantAdmin(Acme), Deny(AcmeWest, Key, role: "Member"));

        var first = await _sut.GetEffectivePermissionsAsync(UserId, Tenant(AcmeWest));
        await _sut.GetEffectivePermissionsAsync(UserId, Tenant(AcmeWest));

        first.IsSystemAdmin.Should().BeFalse();
        first.Chain!.Nodes.Select(n => n.Scope.ScopeId).Should().Equal(AcmeWest, Acme, ScopeIds.System);
        first.CountedScopes.Select(s => s.ScopeId).Should().Equal(AcmeWest, Acme, ScopeIds.System);
        first.Permissions.AllowAll.Should().BeTrue();
        first.Permissions.Denied.Should().BeEquivalentTo(Key);
        first.Permissions.Grants.Should().HaveCount(2);
        await _kit.UserRoles.Received(2).GetScopedGrantsAsync(UserId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<GroundUp.Auth.Core.Dtos.ImplicitGrantCandidate>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetEffectivePermissionsAsync_SystemAdmin_NoGrantsRead()
    {
        _kit.GivenSystemAdmin(UserId);

        var report = await _sut.GetEffectivePermissionsAsync(UserId, Tenant(AcmeWest));

        report.IsSystemAdmin.Should().BeTrue();
        report.Chain!.Nodes.Select(n => n.Scope.ScopeId).Should().Equal(AcmeWest, Acme, ScopeIds.System);
        await _kit.UserRoles.DidNotReceiveWithAnyArgs().GetScopedGrantsAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task GetEffectivePermissionsAsync_UnknownScope_NoChain()
    {
        var unknown = Guid.NewGuid();
        _kit.GivenNoChain(unknown);

        var report = await _sut.GetEffectivePermissionsAsync(UserId, Tenant(unknown));

        report.Chain.Should().BeNull();
        report.CountedScopes.Should().BeEmpty();
        report.Permissions.Should().BeSameAs(EffectivePermissions.None);
    }

    private Task<bool> Check(Guid tenantId) => _sut.HasPermissionAtScopeAsync(UserId, Key, Tenant(tenantId));
}
