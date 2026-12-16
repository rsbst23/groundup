using FluentAssertions;
using static GroundUp.Tests.Unit.Auth.Permissions.PermissionDefinitions;

namespace GroundUp.Tests.Unit.Auth.Permissions;

public sealed class PermissionDefinitionTests
{
    [Theory]
    [InlineData("auth.members.read", "auth", "members", "read")]
    [InlineData("auth.role-policies.create", "auth", "role-policies", "create")]
    [InlineData("settings.below.update", "settings", "below", "update")]
    [InlineData("settings.read", "settings", "settings", "read")]
    public void ModuleResourceOperation_AreReadFromTheKey(string key, string module, string resource, string operation)
    {
        var definition = Read(key);

        definition.Module.Should().Be(module);
        definition.Resource.Should().Be(resource);
        definition.Operation.Should().Be(operation);
    }
}
