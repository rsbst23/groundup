using FluentAssertions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Services.Scopes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Unit.Services.Scopes;

/// <summary>
/// Tests for <see cref="ScopeHierarchyStartupCheck"/> and the scope registrations.
/// </summary>
public sealed class ScopeHierarchyStartupCheckTests
{
    [Fact]
    public async Task StartAsync_EveryLevelHasAHierarchy_Starts()
    {
        var services = new ServiceCollection();
        services.AddGroundUpScopes();

        await StartCheckAsync(services);
    }

    [Fact]
    public async Task StartAsync_ApplicationLevelWithoutHierarchy_Throws()
    {
        var services = new ServiceCollection();
        services.AddGroundUpScopes(l => l.AddLevel("workspace", "Workspace", ScopeLevelKeys.Tenant, inheritsRoles: false));

        var act = () => StartCheckAsync(services);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*workspace*AddScopeHierarchy*");
    }

    [Fact]
    public async Task StartAsync_ApplicationLevelWithItsHierarchy_Starts()
    {
        var services = new ServiceCollection();
        services.AddGroundUpScopes(l => l.AddLevel("workspace", "Workspace", ScopeLevelKeys.Tenant, inheritsRoles: false));
        var workspace = Substitute.For<IScopeHierarchy>();
        workspace.LevelKey.Returns("workspace");
        services.AddScoped(_ => workspace);

        await StartCheckAsync(services);
    }

    [Fact]
    public void AddGroundUpScopes_RegistersTheChainCurrentScopeAndBuiltInHierarchies()
    {
        var services = new ServiceCollection();

        services.AddGroundUpScopes();
        services.AddGroundUpScopes();

        services.Should().ContainSingle(d => d.ServiceType == typeof(IScopeChainService) && d.ImplementationType == typeof(ScopeChainService));
        services.Should().ContainSingle(d => d.ServiceType == typeof(ICurrentScope) && d.ImplementationType == typeof(DefaultCurrentScope));
        services.Should().ContainSingle(d => d.ServiceType == typeof(IScopeHierarchy) && d.ImplementationType == typeof(SystemScopeHierarchy));
        services.Should().ContainSingle(d => d.ServiceType == typeof(IScopeHierarchy) && d.ImplementationType == typeof(FlatTenantHierarchy));
        services.Should().ContainSingle(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(ScopeHierarchyStartupCheck));
    }

    [Fact]
    public void AddScopeHierarchy_Twice_RegistersOnce()
    {
        var services = new ServiceCollection();

        services.AddScopeHierarchy<SystemScopeHierarchy>();
        services.AddScopeHierarchy<SystemScopeHierarchy>();

        services.Should().ContainSingle(d => d.ImplementationType == typeof(SystemScopeHierarchy));
    }

    private static async Task StartCheckAsync(IServiceCollection services)
    {
        await using var provider = services.BuildServiceProvider();
        var check = new ScopeHierarchyStartupCheck(
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<IOptions<ScopeLevelOptions>>());
        await check.StartAsync(CancellationToken.None);
    }
}
