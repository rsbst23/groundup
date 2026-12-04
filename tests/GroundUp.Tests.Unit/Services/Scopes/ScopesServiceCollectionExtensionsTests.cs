using FluentAssertions;
using GroundUp.Core.Abstractions;
using GroundUp.Data.Abstractions;
using GroundUp.Services.Scopes;
using GroundUp.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GroundUp.Tests.Unit.Services.Scopes;

/// <summary>
/// Tests for <see cref="ScopesServiceCollectionExtensions.AddGroundUpScopes"/>.
/// </summary>
public sealed class ScopesServiceCollectionExtensionsTests
{
    [Fact]
    public void AddGroundUpScopes_CalledTwice_RegistersServicesOnceAndAppliesEveryConfiguration()
    {
        var services = new ServiceCollection();

        services.AddGroundUpScopes(l => l.AddLevel("workspace", "Workspace", "tenant", inheritsRoles: false));
        services.AddGroundUpScopes(l => l.AddLevel("folder", "Folder", "workspace", inheritsRoles: true));

        services.Count(d => d.ServiceType == typeof(IScopeLevelRegistry)).Should().Be(1);
        services.Count(d => d.ImplementationType == typeof(ScopeLevelSeeder)).Should().Be(1);
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IOptions<ScopeLevelOptions>>().Value.GetDefinitions()
            .Select(d => d.Key).Should().Equal("system", "tenant", "workspace", "folder");
    }

    [Fact]
    public void AddGroundUpSettings_AfterAddGroundUpScopes_KeepsTheApplicationLevels()
    {
        var services = new ServiceCollection();

        services.AddGroundUpScopes(l => l.WithoutTenantLevel());
        services.AddGroundUpSettings();

        services.Count(d => d.ImplementationType == typeof(ScopeLevelSeeder)).Should().Be(1);
        services.Should().Contain(d => d.ServiceType == typeof(IDataSeeder) && d.ImplementationType == typeof(ScopeLevelSeeder));
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IOptions<ScopeLevelOptions>>().Value.GetDefinitions()
            .Select(d => d.Key).Should().Equal("system");
    }

    [Fact]
    public void AddGroundUpScopes_InvalidRegistration_FailsWhenTheOptionsAreRead()
    {
        var services = new ServiceCollection();
        services.AddGroundUpScopes(l => l.AddLevel("workspace", "Workspace", "team", inheritsRoles: false));
        using var provider = services.BuildServiceProvider();

        var act = () => provider.GetRequiredService<IOptions<ScopeLevelOptions>>().Value;

        act.Should().Throw<OptionsValidationException>().WithMessage("*'team', which is not registered*");
    }
}
