using FluentAssertions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services;
using GroundUp.Core.Results;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using NSubstitute;
using static GroundUp.Tests.Unit.Auth.TestHelpers.PermissionServiceKit;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// GU-96, GU-103 and GU-105: cached permissions carry the chain scopes' and the user's versions, so a bump makes
/// the entry reload; and the permission summary used by <c>/auth/me</c> and the escalation guard.
/// </summary>
public sealed class PermissionServiceVersionTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid TenantId = Guid.NewGuid();

    private readonly PermissionServiceKit _kit = new(TenantId);
    private readonly PermissionService _sut;

    public PermissionServiceVersionTests()
    {
        _kit.GivenGrants(UserId, Allow(TenantId, "docs.write"), Allow(TenantId, "docs.read"));
        _sut = _kit.Create();
    }

    // ── Versions ──────────────────────────────────────────────────

    [Fact]
    public async Task GetUserPermissionsAsync_TenantBumped_Reloads()
    {
        await _sut.GetUserPermissionsAsync(UserId);
        _kit.GivenGrants(UserId, Allow(TenantId, "docs.read"));

        _kit.Versions.Bump(TenantId);
        var after = await _sut.GetUserPermissionsAsync(UserId);

        after.Should().BeEquivalentTo("docs.read");
        await ReceivedGrantReads(2);
    }

    [Fact]
    public async Task GetUserPermissionsAsync_UserBumped_Reloads()
    {
        await _sut.GetUserPermissionsAsync(UserId);
        _kit.GivenGrants(UserId, Allow(TenantId, "docs.read"));

        _kit.Versions.BumpUser(UserId);
        var after = await _sut.GetUserPermissionsAsync(UserId);

        after.Should().BeEquivalentTo("docs.read");
        await ReceivedGrantReads(2);
    }

    [Fact]
    public async Task GetUserPermissionsAsync_NoBump_UsesTheCache()
    {
        await _sut.GetUserPermissionsAsync(UserId);
        _kit.GivenGrants(UserId, Allow(TenantId, "docs.read"));

        var after = await _sut.GetUserPermissionsAsync(UserId);

        after.Should().BeEquivalentTo("docs.read", "docs.write");
        await ReceivedGrantReads(1);
    }

    [Fact]
    public async Task GetUserPermissionsAsync_AnotherScopeOrUserBumped_UsesTheCache()
    {
        await _sut.GetUserPermissionsAsync(UserId);

        _kit.Versions.Bump(Guid.NewGuid());
        _kit.Versions.BumpUser(Guid.NewGuid());
        await _sut.GetUserPermissionsAsync(UserId);

        await ReceivedGrantReads(1);
    }

    [Fact]
    public async Task GetUserPermissionsAsync_BumpDuringTheLoad_StoredSetIsStale()
    {
        // A change saved while the first load runs: the version is read before loading, so the set
        // stored by that load must not be trusted afterwards
        var grants = OperationResult<List<ScopedGrantDto>>.Ok([Allow(TenantId, "docs.read")]);
        _kit.UserRoles.GetScopedGrantsAsync(UserId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<GroundUp.Auth.Core.Dtos.ImplicitGrantCandidate>>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _kit.Versions.Bump(TenantId);
                return grants;
            }, _ => grants);

        await _sut.GetUserPermissionsAsync(UserId);
        await _sut.GetUserPermissionsAsync(UserId);
        await _sut.GetUserPermissionsAsync(UserId);

        await ReceivedGrantReads(2);
    }

    [Fact]
    public void Versions_StartAtZeroAndIncrementPerScopeAndPerUser()
    {
        var other = Guid.NewGuid();

        _kit.Versions.Current(TenantId).Should().Be(0);
        _kit.Versions.Bump(TenantId).Should().Be(1);
        _kit.Versions.Bump(TenantId).Should().Be(2);
        _kit.Versions.Current(other).Should().Be(0);

        _kit.Versions.CurrentUser(UserId).Should().Be(0);
        _kit.Versions.BumpUser(UserId).Should().Be(1);
        _kit.Versions.CurrentUser(other).Should().Be(0);
        _kit.Versions.Current(UserId).Should().Be(0, "scope and user versions are kept apart");
    }

    // ── Summary ───────────────────────────────────────────────────

    [Fact]
    public async Task GetPermissionSummaryAsync_Member_SortedKeys()
    {
        var summary = await _sut.GetPermissionSummaryAsync(UserId);

        summary.Should().BeEquivalentTo(new PermissionSummaryDto(false, ["docs.read", "docs.write"]), o => o.WithStrictOrdering());
    }

    [Fact]
    public async Task GetPermissionSummaryAsync_MemberWithDenies_ListsThemSortedAndLeavesThemOutOfPermissions()
    {
        _kit.GivenGrants(UserId,
            Allow(TenantId, "docs.read"), Allow(TenantId, "docs.write"),
            Deny(TenantId, "docs.write"), Deny(TenantId, "billing.view"));

        var summary = await _sut.GetPermissionSummaryAsync(UserId);

        summary.AllPermissions.Should().BeFalse();
        summary.Permissions.Should().Equal("docs.read");
        summary.DeniedPermissions.Should().Equal("billing.view", "docs.write");
    }

    [Fact]
    public async Task GetPermissionSummaryAsync_TenantAdmin_AllPermissions()
    {
        _kit.GivenGrants(UserId, TenantAdmin(TenantId), Deny(TenantId, "docs.write", role: "Auditor"));

        var summary = await _sut.GetPermissionSummaryAsync(UserId);

        summary.AllPermissions.Should().BeTrue();
        summary.Permissions.Should().BeEmpty();
        summary.DeniedPermissions.Should().BeEmpty("a Deny in their own tenant does not restrict a TenantAdmin");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetPermissionSummaryAsync_SystemAdmin_AllPermissionsWithOrWithoutATenant(bool hasTenant)
    {
        if (!hasTenant)
        {
            _kit.GivenCurrentScope(SystemScope);
        }

        _kit.GivenSystemAdmin(UserId);

        (await _sut.GetPermissionSummaryAsync(UserId)).AllPermissions.Should().BeTrue();
    }

    [Fact]
    public async Task GetPermissionSummaryAsync_Tenantless_OnlySystemGrants()
    {
        _kit.GivenCurrentScope(SystemScope);

        var summary = await _sut.GetPermissionSummaryAsync(UserId);

        summary.Should().BeEquivalentTo(new PermissionSummaryDto(false, []), "the tenant's grants do not count at System");
    }

    [Fact]
    public async Task GetPermissionSummaryAsync_NoCurrentScope_NothingWithoutReading()
    {
        _kit.GivenCurrentScope(null);

        var summary = await _sut.GetPermissionSummaryAsync(UserId);

        summary.Should().BeEquivalentTo(new PermissionSummaryDto(false, []));
        await ReceivedGrantReads(0);
    }

    [Fact]
    public async Task GetPermissionSummaryAsync_NoUser_NothingWithoutReading()
    {
        var summary = await _sut.GetPermissionSummaryAsync(Guid.Empty);

        summary.AllPermissions.Should().BeFalse();
        summary.Permissions.Should().BeEmpty();
        summary.DeniedPermissions.Should().BeEmpty();
        await _kit.UserRoles.DidNotReceiveWithAnyArgs().IsSystemAdminAsync(default, default);
    }

    private Task ReceivedGrantReads(int count)
        => _kit.UserRoles.Received(count).GetScopedGrantsAsync(UserId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<GroundUp.Auth.Core.Dtos.ImplicitGrantCandidate>>(), Arg.Any<CancellationToken>());
}
