using FluentAssertions;
using GroundUp.Auth.Core.Roles;
using GroundUp.Auth.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Tests.Unit.Auth.Roles;

public sealed class BuiltInRoleRegistrationTests
{
    [Fact]
    public void AddBuiltInRoles_RegistersTheProviderAndTheCatalogue()
    {
        var services = new ServiceCollection();
        services.AddBuiltInRoles<ReaderRoleProvider>();
        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<BuiltInRoleCatalog>().All.Should().ContainSingle(r => r.Name == "Reader");
    }

    [Fact]
    public void AddBuiltInRoles_TwiceForTheSameProvider_RegistersItOnce()
    {
        var services = new ServiceCollection();
        services.AddBuiltInRoles<ReaderRoleProvider>();
        services.AddBuiltInRoles<ReaderRoleProvider>();
        using var provider = services.BuildServiceProvider();

        provider.GetServices<IBuiltInRoleProvider>().Should().ContainSingle();
    }
}
