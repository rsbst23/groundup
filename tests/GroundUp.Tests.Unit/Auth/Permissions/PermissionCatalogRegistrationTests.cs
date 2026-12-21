using FluentAssertions;
using GroundUp.Auth.Core.Permissions;
using GroundUp.Auth.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static GroundUp.Tests.Unit.Auth.Permissions.PermissionDefinitions;

namespace GroundUp.Tests.Unit.Auth.Permissions;

/// <summary>An application's own provider, as an application registers one.</summary>
public sealed class OrdersPermissionProvider : IPermissionDefinitionProvider
{
    public IReadOnlyList<PermissionDefinition> GetDefinitions() => [Read("orders.read")];
}

/// <summary>A provider whose only definition breaks the convention, to show the startup check stopping the application.</summary>
public sealed class BrokenPermissionProvider : IPermissionDefinitionProvider
{
    public IReadOnlyList<PermissionDefinition> GetDefinitions() => [Read("orders.manage") with { Name = "" }];
}

public sealed class PermissionCatalogRegistrationTests
{
    private static IConfiguration Configuration() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["GroundUp:Auth:CookieSecure"] = "false"
    }).Build();

    [Fact]
    public void AddPermissionDefinitions_RegistersTheProviderAndTheCatalogue()
    {
        var services = new ServiceCollection();

        services.AddPermissionDefinitions<OrdersPermissionProvider>();

        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<PermissionCatalog>().Find("orders.read").Should().NotBeNull();
    }

    [Fact]
    public void AddPermissionDefinitions_SameProviderTwice_IsRegisteredOnce()
    {
        var services = new ServiceCollection();

        services.AddPermissionDefinitions<OrdersPermissionProvider>();
        services.AddPermissionDefinitions<OrdersPermissionProvider>();

        using var provider = services.BuildServiceProvider();
        provider.GetServices<IPermissionDefinitionProvider>().Should().ContainSingle();
        provider.GetRequiredService<PermissionCatalog>().IsValid.Should().BeTrue();
    }

    [Fact]
    public void AddGroundUpAuth_RegistersTheFrameworksPermissions()
    {
        var services = new ServiceCollection();

        services.AddGroundUpAuth(Configuration());

        using var provider = services.BuildServiceProvider();
        var catalog = provider.GetRequiredService<PermissionCatalog>();
        catalog.All.Should().HaveCount(32);
        catalog.IsValid.Should().BeTrue(string.Join("; ", catalog.Problems));
    }

    [Fact]
    public void AddGroundUpAuth_AnApplicationsPermissionsJoinTheFrameworksInOneCatalogue()
    {
        var services = new ServiceCollection();
        services.AddGroundUpAuth(Configuration());

        services.AddPermissionDefinitions<OrdersPermissionProvider>();

        using var provider = services.BuildServiceProvider();
        var catalog = provider.GetRequiredService<PermissionCatalog>();
        catalog.All.Should().HaveCount(33);
        catalog.Find("orders.read").Should().NotBeNull();
        catalog.Find("auth.roles.read").Should().NotBeNull();
    }

    [Fact]
    public void AddGroundUpAuth_RegistersTheStartupValidator()
    {
        var services = new ServiceCollection();

        services.AddGroundUpAuth(Configuration());

        services.Should().Contain(d => d.ImplementationType == typeof(PermissionCatalogStartupValidator));
    }

    [Fact]
    public async Task Validator_SoundCatalogue_StartsWithoutError()
    {
        var sut = new PermissionCatalogStartupValidator(new PermissionCatalog([new OrdersPermissionProvider()]));

        await sut.StartAsync(CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Validator_UnsoundCatalogue_StopsStartupNamingEveryProblem()
    {
        var sut = new PermissionCatalogStartupValidator(new PermissionCatalog([new BrokenPermissionProvider()]));

        var act = () => sut.StartAsync(CancellationToken.None);

        var thrown = (await act.Should().ThrowAsync<InvalidOperationException>()).Which;
        thrown.Message.Should().Contain("2 problem(s)")
            .And.Contain("orders.manage: 'manage' is not an operation")
            .And.Contain("orders.manage: has no Name");
    }
}
