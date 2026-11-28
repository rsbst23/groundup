using FluentAssertions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services;
using GroundUp.Core.Results;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using NSubstitute;
using static GroundUp.Tests.Unit.Auth.TestHelpers.PermissionServiceKit;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// GU-103 Requirement 4: <see cref="PermissionService.HasPermissionForTenantAsync"/> over a tenant
/// and its parents, its caches and versions, and the explanation read.
/// Acme is the parent of Acme West, which is the parent of Case Tenant.
/// </summary>
public sealed class PermissionServiceHierarchyTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid Acme = Guid.NewGuid();
    private static readonly Guid AcmeWest = Guid.NewGuid();
    private static readonly Guid CaseTenant = Guid.NewGuid();
    private const string Key = "settings.manage.tenant";

    private readonly PermissionServiceKit _kit = new(Acme);
    private readonly PermissionService _sut;

    public PermissionServiceHierarchyTests()
    {
        _kit.GivenChain(CaseTenant, AcmeWest, Acme);
        _kit.GivenChain(AcmeWest, Acme);
        _kit.GivenChain(Acme);
        _sut = _kit.Create();
    }

    [Fact]
    public async Task ParentAllow_NothingInTheChildren_Inherits()
    {
        _kit.GivenGrants(UserId, Allow(Acme, Key));

        (await Check(CaseTenant)).Should().BeTrue();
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
    public async Task SuperAdmin_AllowedWithoutReadingTheChain()
    {
        _kit.GivenSuperAdmin(UserId);
        _kit.GivenGrants(UserId, Deny(Acme, Key));

        (await Check(CaseTenant)).Should().BeTrue();
        await _kit.Ancestry.DidNotReceiveWithAnyArgs().GetChainAsync(default, default);
    }

    [Fact]
    public async Task UnknownTenant_Refused()
    {
        var unknown = Guid.NewGuid();
        _kit.Ancestry.GetChainAsync(unknown, Arg.Any<CancellationToken>())
            .Returns(OperationResult<TenantChainDto>.Ok(new TenantChainDto([], true)));
        _kit.GivenGrants(UserId, TenantAdmin(unknown));

        (await Check(unknown)).Should().BeFalse();
    }

    [Fact]
    public async Task BrokenChain_Refused()
    {
        var looped = Guid.NewGuid();
        _kit.Ancestry.GetChainAsync(looped, Arg.Any<CancellationToken>())
            .Returns(OperationResult<TenantChainDto>.Ok(new TenantChainDto([looped, Acme], IsComplete: false)));
        _kit.GivenGrants(UserId, TenantAdmin(looped));

        (await Check(looped)).Should().BeFalse();
    }

    [Fact]
    public async Task NoUserOrNoTenant_Refused()
    {
        (await _sut.HasPermissionForTenantAsync(Guid.Empty, Key, Acme)).Should().BeFalse();
        (await _sut.HasPermissionForTenantAsync(UserId, Key, Guid.Empty)).Should().BeFalse();
    }

    [Fact]
    public async Task ReadsTheChainAndTheGrantsOnce_ThenUsesTheCache()
    {
        _kit.GivenGrants(UserId, Allow(Acme, Key));

        await Check(CaseTenant);
        await Check(CaseTenant);

        await _kit.Ancestry.Received(1).GetChainAsync(CaseTenant, Arg.Any<CancellationToken>());
        await _kit.UserRoles.Received(1).GetGrantsAsync(
            UserId,
            Arg.Is<IReadOnlyCollection<Guid>>(t => t.SequenceEqual(new[] { CaseTenant, AcmeWest, Acme })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChainIsSharedBetweenUsers()
    {
        var otherUser = Guid.NewGuid();

        await Check(CaseTenant);
        await _sut.HasPermissionForTenantAsync(otherUser, Key, CaseTenant);

        await _kit.Ancestry.Received(1).GetChainAsync(CaseTenant, Arg.Any<CancellationToken>());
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
    public async Task UserBumped_Reloads()
    {
        _kit.GivenGrants(UserId, TenantAdmin(Acme));
        (await Check(AcmeWest)).Should().BeTrue();

        _kit.GivenGrants(UserId);
        _kit.Versions.BumpUser(UserId);

        (await Check(AcmeWest)).Should().BeFalse();
    }

    [Fact]
    public async Task UnrelatedTenantBumped_UsesTheCache()
    {
        await Check(CaseTenant);
        _kit.Versions.Bump(Guid.NewGuid());
        await Check(CaseTenant);

        await _kit.UserRoles.Received(1).GetGrantsAsync(UserId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetEffectivePermissionsAsync_ReturnsChainAndGrantsFreshEachTime()
    {
        _kit.GivenGrants(UserId, TenantAdmin(Acme), Deny(AcmeWest, Key, role: "Member"));

        var first = await _sut.GetEffectivePermissionsAsync(UserId, AcmeWest);
        await _sut.GetEffectivePermissionsAsync(UserId, AcmeWest);

        first.IsSuperAdmin.Should().BeFalse();
        first.Chain.TenantIds.Should().Equal(AcmeWest, Acme);
        first.Permissions.AllowAll.Should().BeTrue();
        first.Permissions.Denied.Should().BeEquivalentTo(Key);
        first.Permissions.Grants.Should().HaveCount(2);
        await _kit.UserRoles.Received(2).GetGrantsAsync(UserId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetEffectivePermissionsAsync_SuperAdmin_NoGrantsRead()
    {
        _kit.GivenSuperAdmin(UserId);

        var report = await _sut.GetEffectivePermissionsAsync(UserId, AcmeWest);

        report.IsSuperAdmin.Should().BeTrue();
        report.Chain.TenantIds.Should().Equal(AcmeWest, Acme);
        await _kit.UserRoles.DidNotReceiveWithAnyArgs().GetGrantsAsync(default, default!, default);
    }

    private Task<bool> Check(Guid tenantId) => _sut.HasPermissionForTenantAsync(UserId, Key, tenantId);
}
