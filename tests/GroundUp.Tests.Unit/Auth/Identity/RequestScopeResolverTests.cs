using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Identity;
using GroundUp.Auth.Services.Session;
using GroundUp.Core;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using Microsoft.Extensions.Caching.Memory;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Identity;

/// <summary>GU-112 design §1.2: the scope a request names, for the signed-in user.</summary>
public sealed class RequestScopeResolverTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid TenantA = Guid.NewGuid();
    private static readonly Guid TenantB = Guid.NewGuid();

    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly ITokenRevocationStore _revocations = Substitute.For<ITokenRevocationStore>();
    private readonly ISessionPolicyProvider _policies = Substitute.For<ISessionPolicyProvider>();
    private readonly PermissionCacheVersions _versions = new();
    private readonly RequestScopeResolver _sut;

    private static readonly RequestTokenFacts TokenForA = new(TenantA, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(-5));

    public RequestScopeResolverTests()
    {
        _permissions.GetEffectivePermissionsAsync(default, default, default).ReturnsForAnyArgs(NoGrants());
        _tenants.GetByIdsBypassFilterAsync(default!, default).ReturnsForAnyArgs(
            call => OperationResult<List<TenantDto>>.Ok(call.Arg<IEnumerable<Guid>>().Select(id => Tenant(id)).ToList()));
        _policies.GetPolicyForTenantAsync(default, default).ReturnsForAnyArgs(new SessionPolicy(TimeSpan.FromMinutes(15), TimeSpan.FromHours(8)));
        _sut = new RequestScopeResolver(
            ScopeStubs.Registry(), ScopeStubs.Chains(), _permissions, _memberships, _tenants, _revocations, _policies,
            new MemoryCache(new MemoryCacheOptions()), _versions);
    }

    [Theory]
    [InlineData("")]
    [InlineData("tenant")]
    [InlineData("tenant:not-a-guid")]
    [InlineData(":0195b000-0000-7000-8000-00000000a001")]
    public async Task ResolveAsync_Malformed_BadRequest(string header)
    {
        var result = await _sut.ResolveAsync(UserId, header, TokenForA);

        result.StatusCode.Should().Be(400);
        result.ErrorCode.Should().Be(AuthErrorCodes.InvalidScope);
    }

    [Fact]
    public async Task ResolveAsync_UnknownLevelAndNotAllowed_TheSameNotFound()
    {
        var unknown = await _sut.ResolveAsync(UserId, $"nowhere:{TenantB}", TokenForA);
        var notAllowed = await _sut.ResolveAsync(UserId, $"tenant:{TenantB}", TokenForA);

        unknown.Should().BeEquivalentTo(notAllowed);
        notAllowed.StatusCode.Should().Be(404);
        notAllowed.ErrorCode.Should().Be(AuthErrorCodes.ScopeNotFound);
    }

    [Fact]
    public async Task ResolveAsync_MemberOfTheTokensTenant_AllowedWithoutTheOtherOrganizationChecks()
    {
        GivenMember(TenantA);

        var result = await _sut.ResolveAsync(UserId, $"tenant:{TenantA}", TokenForA);

        result.Allowed.Should().BeTrue();
        result.Scope.Should().Be(PermissionServiceKit.Tenant(TenantA));
        result.TenantId.Should().Be(TenantA);
        await _revocations.DidNotReceiveWithAnyArgs().IsRevokedAsync(default, default, default, default);
    }

    [Fact]
    public async Task ResolveAsync_AnotherOrganization_AllowedAfterItsChecks()
    {
        GivenMember(TenantB);

        var result = await _sut.ResolveAsync(UserId, $"tenant:{TenantB}", TokenForA);

        result.Allowed.Should().BeTrue();
        result.TenantId.Should().Be(TenantB);
        await _revocations.Received(1).IsRevokedAsync(UserId, TenantB, TokenForA.IssuedAt, Arg.Any<CancellationToken>());
        await _policies.Received(1).GetPolicyForTenantAsync(TenantB, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResolveAsync_AnotherOrganization_RevokedThere_Unauthorized()
    {
        GivenMember(TenantB);
        _revocations.IsRevokedAsync(UserId, TenantB, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(true);

        var result = await _sut.ResolveAsync(UserId, $"tenant:{TenantB}", TokenForA);

        result.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task ResolveAsync_AnotherOrganization_PastItsMaximumSessionLength_ReauthRequired()
    {
        GivenMember(TenantB);
        _policies.GetPolicyForTenantAsync(TenantB, Arg.Any<CancellationToken>())
            .Returns(new SessionPolicy(TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(2)));

        var result = await _sut.ResolveAsync(UserId, $"tenant:{TenantB}", TokenForA);

        result.StatusCode.Should().Be(401);
        result.ErrorCode.Should().Be(ErrorCodes.ReauthRequired);
    }

    [Fact]
    public async Task ResolveAsync_EnterpriseOrganizationOrEnterpriseToken_ReauthRequired()
    {
        GivenMember(TenantB);
        GivenEnterprise(TenantB);
        var toEnterprise = await _sut.ResolveAsync(UserId, $"tenant:{TenantB}", TokenForA);

        var resolver = NewResolverWithEnterprise(TenantA);
        GivenMember(TenantB);
        var fromEnterprise = await resolver.ResolveAsync(UserId, $"tenant:{TenantB}", TokenForA);

        toEnterprise.ErrorCode.Should().Be(ErrorCodes.ReauthRequired);
        fromEnterprise.ErrorCode.Should().Be(ErrorCodes.ReauthRequired);
    }

    [Fact]
    public async Task ResolveAsync_SystemScope_SystemAdmin_NoOrganization()
    {
        _permissions.IsSystemAdminAsync(UserId, Arg.Any<CancellationToken>()).Returns(true);

        var result = await _sut.ResolveAsync(UserId, $"system:{ScopeIds.System}", TokenForA);

        result.Allowed.Should().BeTrue();
        result.TenantId.Should().Be(Guid.Empty);
    }

    [Fact]
    public async Task ResolveAsync_EntryCached_UntilTheUsersAccessChanges()
    {
        GivenMember(TenantA);
        await _sut.ResolveAsync(UserId, $"tenant:{TenantA}", TokenForA);
        await _sut.ResolveAsync(UserId, $"tenant:{TenantA}", TokenForA);
        await _memberships.ReceivedWithAnyArgs(1).GetAsync(default, default, default);

        // The membership ends: the revoker bumps the user's version, so the next request checks again
        _memberships.GetAsync(default, default, default).ReturnsForAnyArgs(OperationResult<MembershipDto>.NotFound());
        _versions.BumpUser(UserId);
        var after = await _sut.ResolveAsync(UserId, $"tenant:{TenantA}", TokenForA);

        after.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task ResolveAsync_EntryCached_ARoleOrPolicyChangeOnTheChainChecksAgain()
    {
        GivenMember(TenantA);
        await _sut.ResolveAsync(UserId, $"tenant:{TenantA}", TokenForA);

        _versions.Bump(TenantA);
        await _sut.ResolveAsync(UserId, $"tenant:{TenantA}", TokenForA);

        await _memberships.ReceivedWithAnyArgs(2).GetAsync(default, default, default);
    }

    // ── Helpers ───────────────────────────────────────────────────

    private void GivenMember(Guid tenantId)
        => _memberships.GetAsync(UserId, PermissionServiceKit.Tenant(tenantId), Arg.Any<CancellationToken>())
            .Returns(OperationResult<MembershipDto>.Ok(
                new MembershipDto(Guid.NewGuid(), UserId, PermissionServiceKit.TenantLevelId, tenantId, null, null, MembershipStatus.Active)));

    private readonly HashSet<Guid> _enterprise = [];

    private void GivenEnterprise(Guid tenantId) => _enterprise.Add(tenantId);

    private TenantDto Tenant(Guid id)
        => new(id, "Org", "org", _enterprise.Contains(id) ? TenantType.Enterprise : TenantType.Standard, OnboardingMode.InviteOnly, null,
            _enterprise.Contains(id) ? "realm" : null, true);

    /// <summary>A resolver with a fresh cache, after marking a tenant as enterprise.</summary>
    private RequestScopeResolver NewResolverWithEnterprise(Guid tenantId)
    {
        _enterprise.Clear();
        _enterprise.Add(tenantId);
        return new RequestScopeResolver(
            ScopeStubs.Registry(), ScopeStubs.Chains(), _permissions, _memberships, _tenants, _revocations, _policies,
            new MemoryCache(new MemoryCacheOptions()), _versions);
    }

    private static EffectivePermissionsReport NoGrants()
        => new(false, null, [], new EffectivePermissions(
            false, new HashSet<string>(), new HashSet<string>(), new HashSet<Guid>(), []));
}
