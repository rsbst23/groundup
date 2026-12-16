using FluentAssertions;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Core.Permissions;
using static GroundUp.Tests.Unit.Auth.Permissions.PermissionDefinitions;

namespace GroundUp.Tests.Unit.Auth.Permissions;

public sealed class PermissionCatalogTests
{
    [Fact]
    public void Constructor_SeveralProviders_MergesAllInProviderOrder()
    {
        var catalog = new PermissionCatalog([
            Provider(Read("auth.members.read"), Read("auth.roles.read")),
            Provider(Read("orders.read"))
        ]);

        catalog.All.Select(d => d.Key).Should().Equal("auth.members.read", "auth.roles.read", "orders.read");
        catalog.IsValid.Should().BeTrue();
        catalog.Problems.Should().BeEmpty();
    }

    [Fact]
    public void Constructor_NoProviders_IsAnEmptyValidCatalogue()
    {
        var catalog = new PermissionCatalog([]);

        catalog.All.Should().BeEmpty();
        catalog.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Find_IgnoresCase()
    {
        var catalog = new PermissionCatalog([Provider(Read("auth.members.read"))]);

        catalog.Find("AUTH.Members.READ").Should().NotBeNull().And.Match<PermissionDefinition>(d => d.Key == "auth.members.read");
    }

    [Fact]
    public void Find_UnknownKey_ReturnsNull()
        => new PermissionCatalog([Provider(Read("auth.members.read"))]).Find("auth.roles.read").Should().BeNull();

    [Fact]
    public void Constructor_KeyInTwoProviders_KeepsTheFirstAndReportsTheProblemWithoutThrowing()
    {
        var first = Read("auth.members.read") with { Name = "First" };
        var second = Read("auth.members.read") with { Name = "Second" };

        var catalog = new PermissionCatalog([Provider(first), Provider(second)]);

        catalog.Find("auth.members.read")!.Name.Should().Be("First");
        catalog.IsValid.Should().BeFalse();
        catalog.Problems.Should().ContainSingle().Which.Should().Contain("defined more than once");
    }

    [Fact]
    public void Constructor_DefinitionWithNoKey_DoesNotThrowAndIsReported()
    {
        var catalog = new PermissionCatalog([Provider(Read(" "))]);

        catalog.IsValid.Should().BeFalse();
        catalog.Find("anything").Should().BeNull();
    }

    [Fact]
    public void Problems_UnknownRequirement_IsNamed()
    {
        var catalog = new PermissionCatalog([Provider(Valid("auth.members.delete", PermissionAccessLevel.Write, "auth.members.read"))]);

        catalog.Problems.Should().ContainSingle().Which.Should().Contain("requires 'auth.members.read'");
    }

    [Fact]
    public void SystemOnlyKeys_AreTheDefinitionsFlaggedSystemOnly()
    {
        var catalog = PermissionDefinitions.CatalogWithASystemOnlyKey();

        Assert.Equal([PermissionDefinitions.SystemOnlyKey], catalog.SystemOnlyKeys.ToArray());
        Assert.True(catalog.IsSystemOnly("PLATFORM.licenses.UPDATE"));
        Assert.False(catalog.IsSystemOnly("auth.roles.read"));
    }

    [Fact]
    public void SystemOnlyKeys_NoFrameworkKeyIsSystemOnly()
        => Assert.Empty(new PermissionCatalog([new AuthPermissionDefinitions(), new SettingsPermissionDefinitions()]).SystemOnlyKeys);

    [Fact]
    public void Constructor_NullProviders_Throws()
        => FluentActions.Invoking(() => new PermissionCatalog(null!)).Should().Throw<ArgumentNullException>();
}
