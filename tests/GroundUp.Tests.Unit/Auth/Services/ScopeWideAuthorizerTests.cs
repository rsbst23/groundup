using FluentAssertions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Authorization;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Constants;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Scopes;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary><see cref="ScopeWideAuthorizer"/> (GU-125): every event, one organization's, or none.</summary>
public sealed class ScopeWideAuthorizerTests
{
    private static readonly ScopeLevelDto System = new(Guid.NewGuid(), ScopeLevelKeys.System, "System", null, null, true, true, 0);
    private static readonly ScopeLevelDto Tenant = new(Guid.NewGuid(), ScopeLevelKeys.Tenant, "Tenant", null, System.Id, true, true, 1);
    private readonly ICurrentUser _user = Substitute.For<ICurrentUser>();
    private readonly ITenantContext _tenant = Substitute.For<ITenantContext>();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly IScopeLevelRegistry _levels = Substitute.For<IScopeLevelRegistry>();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _tenantId = Guid.NewGuid();

    public ScopeWideAuthorizerTests()
    {
        _user.UserId.Returns(_userId);
        _tenant.TenantId.Returns(_tenantId);
        _levels.GetAsync(ScopeLevelKeys.System, Arg.Any<CancellationToken>()).Returns(System);
        _levels.GetAsync(ScopeLevelKeys.Tenant, Arg.Any<CancellationToken>()).Returns(Tenant);
    }

    private Task<ScopeWideAccess> AccessAsync() => new ScopeWideAuthorizer(_user, _tenant, _permissions, _levels).AccessAsync(EventsPermissionKeys.Read);

    [Fact]
    public async Task ASystemAdmin_SeesEveryEvent()
    {
        _permissions.IsSystemAdminAsync(_userId, Arg.Any<CancellationToken>()).Returns(true);

        (await AccessAsync()).Should().Be(ScopeWideAccess.Everything);
    }

    [Fact]
    public async Task TheKeyAtTheSystem_SeesEveryEvent()
    {
        _permissions.HasPermissionAtScopeAsync(_userId, EventsPermissionKeys.Read, new ScopeRef(System.Id, ScopeIds.System), Arg.Any<CancellationToken>()).Returns(true);

        (await AccessAsync()).Should().Be(ScopeWideAccess.Everything);
    }

    [Fact]
    public async Task TheKeyAtTheOrganization_SeesItsEvents()
    {
        _permissions.HasPermissionAtScopeAsync(_userId, EventsPermissionKeys.Read, new ScopeRef(Tenant.Id, _tenantId), Arg.Any<CancellationToken>()).Returns(true);

        (await AccessAsync()).Should().Be(ScopeWideAccess.Of(_tenantId));
    }

    [Fact]
    public async Task WithoutTheKey_OrSignedOut_SeesNone()
    {
        (await AccessAsync()).Should().Be(ScopeWideAccess.None);
        _user.UserId.Returns(Guid.Empty);
        (await AccessAsync()).Should().Be(ScopeWideAccess.None);
    }
}