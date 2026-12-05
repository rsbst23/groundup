using FluentAssertions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Scopes;
using GroundUp.Services.Settings;
using NSubstitute;

namespace GroundUp.Tests.Unit.Services.Settings;

/// <summary>
/// Unit tests for <see cref="DefaultScopeChainProvider"/>: the settings chain is the current scope's
/// whole chain (GU-105), with a fallback when the chain cannot be built.
/// </summary>
public sealed class DefaultScopeChainProviderTests
{
    private static readonly ScopeLevelDto SystemLevel =
        new(Guid.NewGuid(), ScopeLevelKeys.System, "System", null, null, false, false, 0);

    private static readonly ScopeLevelDto TenantLevel =
        new(Guid.NewGuid(), ScopeLevelKeys.Tenant, "Tenant", null, SystemLevel.Id, true, true, 1);

    private static readonly ScopeLevelDto WorkspaceLevel =
        new(Guid.NewGuid(), "workspace", "Workspace", null, TenantLevel.Id, false, false, 2);

    private readonly ICurrentScope _currentScope = Substitute.For<ICurrentScope>();
    private readonly IScopeChainService _chains = Substitute.For<IScopeChainService>();
    private readonly IScopeLevelRegistry _registry = Substitute.For<IScopeLevelRegistry>();

    public DefaultScopeChainProviderTests()
    {
        _registry.GetAsync(ScopeLevelKeys.System, Arg.Any<CancellationToken>()).Returns(SystemLevel);
    }

    private DefaultScopeChainProvider Create() => new(_currentScope, _chains, _registry);

    [Fact]
    public async Task GetScopeChainAsync_WorkspaceInChildTenant_IsTheWholeChainMostSpecificFirst()
    {
        // Arrange: Case 1042 → Acme West → Acme → System
        var workspace = new ScopeRef(WorkspaceLevel.Id, Guid.NewGuid());
        var acmeWest = new ScopeRef(TenantLevel.Id, Guid.NewGuid());
        var acme = new ScopeRef(TenantLevel.Id, Guid.NewGuid());
        var system = new ScopeRef(SystemLevel.Id, ScopeIds.System);
        _currentScope.GetAsync(Arg.Any<CancellationToken>()).Returns(workspace);
        _chains.GetChainAsync(workspace, Arg.Any<CancellationToken>()).Returns(new ScopeChain(
        [
            new ScopeNode(workspace, "workspace", "Case 1042", acmeWest),
            new ScopeNode(acmeWest, "tenant", "Acme West", acme),
            new ScopeNode(acme, "tenant", "Acme", system),
            new ScopeNode(system, "system", "System", null)
        ]));

        // Act
        var result = await Create().GetScopeChainAsync();

        // Assert
        result.Select(e => (e.LevelId, e.ScopeId)).Should().Equal(
            (workspace.LevelId, workspace.ScopeId),
            (acmeWest.LevelId, acmeWest.ScopeId),
            (acme.LevelId, acme.ScopeId),
            (SystemLevel.Id, ScopeIds.System));
    }

    [Fact]
    public async Task GetScopeChainAsync_ChainCannotBeBuilt_IsTheScopeThenSystem()
    {
        // Arrange: a tenant id the hierarchy does not know
        var tenant = new ScopeRef(TenantLevel.Id, Guid.NewGuid());
        _currentScope.GetAsync(Arg.Any<CancellationToken>()).Returns(tenant);
        _chains.GetChainAsync(tenant, Arg.Any<CancellationToken>()).Returns((ScopeChain?)null);

        // Act
        var result = await Create().GetScopeChainAsync();

        // Assert
        result.Select(e => (e.LevelId, e.ScopeId)).Should().Equal(
            (tenant.LevelId, tenant.ScopeId),
            (SystemLevel.Id, ScopeIds.System));
    }

    [Fact]
    public async Task GetScopeChainAsync_SystemScopeWithoutChain_IsSystemOnce()
    {
        var system = new ScopeRef(SystemLevel.Id, ScopeIds.System);
        _currentScope.GetAsync(Arg.Any<CancellationToken>()).Returns(system);
        _chains.GetChainAsync(system, Arg.Any<CancellationToken>()).Returns((ScopeChain?)null);

        var result = await Create().GetScopeChainAsync();

        result.Should().ContainSingle().Which.LevelId.Should().Be(SystemLevel.Id);
    }

    [Fact]
    public async Task GetScopeChainAsync_NoCurrentScope_IsEmpty()
    {
        _currentScope.GetAsync(Arg.Any<CancellationToken>()).Returns((ScopeRef?)null);

        (await Create().GetScopeChainAsync()).Should().BeEmpty();
    }
}
