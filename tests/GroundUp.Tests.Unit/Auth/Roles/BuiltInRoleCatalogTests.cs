using FluentAssertions;
using GroundUp.Auth.Core.Permissions;
using GroundUp.Auth.Core.Roles;
using static GroundUp.Tests.Unit.Auth.Permissions.PermissionDefinitions;

namespace GroundUp.Tests.Unit.Auth.Roles;

/// <summary>A provider of one sound role, as an application registers one.</summary>
public sealed class ReaderRoleProvider : IBuiltInRoleProvider
{
    public IReadOnlyList<BuiltInRoleDefinition> GetDefinitions() =>
        [new BuiltInRoleDefinition("Reader", "Reads orders.", "team", ["orders.read"])];
}

public sealed class BuiltInRoleCatalogTests
{
    private sealed class Provider(params BuiltInRoleDefinition[] roles) : IBuiltInRoleProvider
    {
        public IReadOnlyList<BuiltInRoleDefinition> GetDefinitions() => roles;
    }

    private static BuiltInRoleDefinition Role(string name = "Reader", string level = "team", params string[] keys)
        => new(name, "Reads orders.", level, keys.Length == 0 ? ["orders.read"] : keys);

    private static PermissionCatalog Permissions(params PermissionDefinition[] definitions)
        => new([new PermissionProvider(definitions.Length == 0 ? [Read("orders.read")] : definitions)]);

    private sealed class PermissionProvider(IReadOnlyList<PermissionDefinition> definitions) : IPermissionDefinitionProvider
    {
        public IReadOnlyList<PermissionDefinition> GetDefinitions() => definitions;
    }

    [Fact]
    public void Catalog_OfASoundRole_HasNoProblems()
    {
        var catalog = new BuiltInRoleCatalog([new Provider(Role())]);
        catalog.Problems.Should().BeEmpty();
        catalog.ValidateAgainst(Permissions(), ["system", "tenant", "team"]).Should().BeEmpty();
        catalog.All.Should().ContainSingle();
    }

    [Fact]
    public void Catalog_WithNoProviders_IsEmptyAndSound()
    {
        var catalog = new BuiltInRoleCatalog([]);
        catalog.All.Should().BeEmpty();
        catalog.Problems.Should().BeEmpty();
    }

    [Theory]
    [InlineData("", "team", "needs a name")]
    [InlineData("Reader", "", "assignable level is missing")]
    public void Catalog_ABrokenField_IsReported(string name, string level, string expected)
    {
        var catalog = new BuiltInRoleCatalog([new Provider(Role(name, level))]);
        catalog.Problems.Should().ContainSingle(p => p.Contains(expected));
    }

    [Fact]
    public void Catalog_ARoleWithoutPermissions_IsReported()
    {
        var catalog = new BuiltInRoleCatalog([new Provider(new BuiltInRoleDefinition("Empty", "Nothing.", "team", []))]);
        catalog.Problems.Should().ContainSingle(p => p.Contains("at least one permission"));
    }

    [Fact]
    public void Catalog_AnInvalidAndADuplicatePermissionKey_AreReported()
    {
        var catalog = new BuiltInRoleCatalog([new Provider(Role(keys: ["Orders Read", "orders.read", "ORDERS.READ"]))]);
        catalog.Problems.Should().Contain(p => p.Contains("'Orders Read' is not a valid permission key"));
        catalog.Problems.Should().Contain(p => p.Contains("listed twice"));
    }

    [Fact]
    public void Catalog_TwoRolesWithTheSameName_AreReported()
    {
        var catalog = new BuiltInRoleCatalog([new Provider(Role("Reader"), Role("reader"))]);
        catalog.Problems.Should().ContainSingle(p => p.Contains("defined twice"));
    }

    [Fact]
    public void ValidateAgainst_AnUnknownPermission_IsReported()
    {
        var catalog = new BuiltInRoleCatalog([new Provider(Role(keys: ["orders.update"]))]);
        catalog.ValidateAgainst(Permissions(), ["team"]).Should().ContainSingle(p => p.Contains("'orders.update' is not in the permission catalogue"));
    }

    [Fact]
    public void ValidateAgainst_AnUnknownLevel_IsReported()
    {
        var catalog = new BuiltInRoleCatalog([new Provider(Role(level: "project"))]);
        catalog.ValidateAgainst(Permissions(), ["system", "tenant"]).Should().ContainSingle(p => p.Contains("level 'project' is not registered"));
    }

    [Fact]
    public void ValidateAgainst_ASystemOnlyPermissionBelowSystem_IsReported()
    {
        var systemOnly = Valid("platform.licenses.update", GroundUp.Auth.Core.Enums.PermissionAccessLevel.Write) with { SystemOnly = true };
        var catalog = new BuiltInRoleCatalog([new Provider(Role(keys: ["platform.licenses.update"]))]);
        catalog.ValidateAgainst(Permissions(systemOnly), ["system", "team"]).Should().ContainSingle(p => p.Contains("System-only"));
        new BuiltInRoleCatalog([new Provider(Role(level: "system", keys: ["platform.licenses.update"]))])
            .ValidateAgainst(Permissions(systemOnly), ["system", "team"]).Should().BeEmpty();
    }

    [Fact]
    public void Scanner_FindsTheProvidersOfAnAssembly_AndChecksTheirKeys()
    {
        var scan = BuiltInRoleScanner.Scan([typeof(ReaderRoleProvider).Assembly], Permissions());
        scan.Providers.Should().Contain(p => p is ReaderRoleProvider);
        scan.Problems.Should().BeEmpty();
        BuiltInRoleScanner.Scan([typeof(ReaderRoleProvider).Assembly], Permissions(Read("other.read")))
            .Problems.Should().Contain(p => p.Contains("'orders.read' is not in the permission catalogue"));
    }
}
