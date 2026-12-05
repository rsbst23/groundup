using FluentAssertions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Scopes;
using GroundUp.Services.Scopes;
using NSubstitute;

namespace GroundUp.Tests.Unit.Services.Scopes;

/// <summary>
/// Tests for <see cref="DefaultCurrentScope"/> (the current scope without the auth module).
/// </summary>
public sealed class DefaultCurrentScopeTests
{
    private static readonly ScopeLevelDto System = new(Guid.NewGuid(), "system", "System", null, null, false, false, 0);
    private static readonly ScopeLevelDto Tenant = new(Guid.NewGuid(), "tenant", "Tenant", null, System.Id, true, true, 1);

    private readonly ITenantContext _tenantContext = Substitute.For<ITenantContext>();
    private readonly IScopeLevelRegistry _registry = Substitute.For<IScopeLevelRegistry>();

    private DefaultCurrentScope Create(ScopeLevelDto? system, ScopeLevelDto? tenant)
    {
        _registry.GetAsync("system", Arg.Any<CancellationToken>()).Returns(system);
        _registry.GetAsync("tenant", Arg.Any<CancellationToken>()).Returns(tenant);
        return new DefaultCurrentScope(_tenantContext, _registry);
    }

    [Fact]
    public async Task GetAsync_CurrentTenant_IsTheTenantScope()
    {
        var tenantId = Guid.NewGuid();
        _tenantContext.TenantId.Returns(tenantId);

        (await Create(System, Tenant).GetAsync()).Should().Be(new ScopeRef(Tenant.Id, tenantId));
    }

    [Fact]
    public async Task GetAsync_NoTenant_IsSystem()
    {
        _tenantContext.TenantId.Returns(Guid.Empty);

        (await Create(System, Tenant).GetAsync()).Should().Be(new ScopeRef(System.Id, ScopeIds.System));
    }

    [Fact]
    public async Task GetAsync_TenantButNoTenantLevel_IsSystem()
    {
        _tenantContext.TenantId.Returns(Guid.NewGuid());

        (await Create(System, null).GetAsync()).Should().Be(new ScopeRef(System.Id, ScopeIds.System));
    }

    [Fact]
    public async Task GetAsync_LevelsNotSynced_IsNull()
    {
        _tenantContext.TenantId.Returns(Guid.Empty);

        (await Create(null, null).GetAsync()).Should().BeNull();
    }
}
