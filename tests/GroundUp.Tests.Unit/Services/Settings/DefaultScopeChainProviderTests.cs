using FluentAssertions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Scopes;
using GroundUp.Services.Settings;
using NSubstitute;

namespace GroundUp.Tests.Unit.Services.Settings;

/// <summary>
/// Unit tests for <see cref="DefaultScopeChainProvider"/>.
/// </summary>
public sealed class DefaultScopeChainProviderTests
{
    private static readonly ScopeLevelDto SystemLevel =
        new(Guid.NewGuid(), ScopeLevelKeys.System, "System", null, null, false, false, 0);

    private static readonly ScopeLevelDto TenantLevel =
        new(Guid.NewGuid(), ScopeLevelKeys.Tenant, "Tenant", null, SystemLevel.Id, true, true, 1);

    private static IScopeLevelRegistry CreateRegistry(ScopeLevelDto? system, ScopeLevelDto? tenant)
    {
        var registry = Substitute.For<IScopeLevelRegistry>();
        registry.GetAsync(ScopeLevelKeys.System, Arg.Any<CancellationToken>()).Returns(system);
        registry.GetAsync(ScopeLevelKeys.Tenant, Arg.Any<CancellationToken>()).Returns(tenant);
        return registry;
    }

    private static ITenantContext CreateTenantContext(Guid tenantId)
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);
        return tenantContext;
    }

    [Fact]
    public async Task GetScopeChainAsync_TenantIdSetAndTenantLevelExists_ReturnsSingleEntryScopeChain()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var provider = new DefaultScopeChainProvider(CreateTenantContext(tenantId), CreateRegistry(null, TenantLevel));

        // Act
        var result = await provider.GetScopeChainAsync();

        // Assert
        result.Should().HaveCount(1);
        result[0].LevelId.Should().Be(TenantLevel.Id);
        result[0].ScopeId.Should().Be(tenantId);
    }

    [Fact]
    public async Task GetScopeChainAsync_TenantAndSystemLevelsExist_ReturnsTenantFirstThenSystem()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var provider = new DefaultScopeChainProvider(CreateTenantContext(tenantId), CreateRegistry(SystemLevel, TenantLevel));

        // Act
        var result = await provider.GetScopeChainAsync();

        // Assert: most specific first
        result.Should().HaveCount(2);
        result[0].LevelId.Should().Be(TenantLevel.Id);
        result[0].ScopeId.Should().Be(tenantId);
        result[1].LevelId.Should().Be(SystemLevel.Id);
        result[1].ScopeId.Should().Be(ScopeIds.System);
    }

    [Fact]
    public async Task GetScopeChainAsync_NoTenantContext_ReturnsSystemOnly()
    {
        // Arrange
        var provider = new DefaultScopeChainProvider(CreateTenantContext(Guid.Empty), CreateRegistry(SystemLevel, TenantLevel));

        // Act
        var result = await provider.GetScopeChainAsync();

        // Assert
        result.Should().ContainSingle();
        result[0].LevelId.Should().Be(SystemLevel.Id);
    }

    [Fact]
    public async Task GetScopeChainAsync_TenantIdIsEmpty_ReturnsEmptyList()
    {
        // Arrange
        var provider = new DefaultScopeChainProvider(CreateTenantContext(Guid.Empty), CreateRegistry(null, null));

        // Act
        var result = await provider.GetScopeChainAsync();

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public async Task GetScopeChainAsync_TenantLevelNotFound_ReturnsSystemOnly()
    {
        // Arrange
        var provider = new DefaultScopeChainProvider(CreateTenantContext(Guid.NewGuid()), CreateRegistry(SystemLevel, null));

        // Act
        var result = await provider.GetScopeChainAsync();

        // Assert: the System level is always part of the chain
        result.Should().ContainSingle();
        result[0].LevelId.Should().Be(SystemLevel.Id);
    }
}