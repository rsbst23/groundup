using FluentAssertions;
using GroundUp.Core.Scopes;
using GroundUp.Services.Scopes;

namespace GroundUp.Tests.Unit.Services.Scopes;

/// <summary>
/// Tests for <see cref="ScopeLevelOptions"/>, <see cref="ScopeLevelBuilder"/> and
/// <see cref="ScopeLevelOptionsValidator"/> (GU-105 Requirement 1).
/// </summary>
public sealed class ScopeLevelOptionsTests
{
    private readonly ScopeLevelOptionsValidator _validator = new();

    [Fact]
    public void GetDefinitions_Defaults_ReturnsSystemThenTenant()
    {
        var definitions = new ScopeLevelOptions().GetDefinitions();

        definitions.Select(d => d.Key).Should().Equal(ScopeLevelKeys.System, ScopeLevelKeys.Tenant);
        var system = definitions[0];
        system.ParentKey.Should().BeNull();
        system.InheritsRoles.Should().BeFalse();
        system.AllowsNesting.Should().BeFalse();
        system.DisplayOrder.Should().Be(0);
        var tenant = definitions[1];
        tenant.ParentKey.Should().Be(ScopeLevelKeys.System);
        tenant.InheritsRoles.Should().BeTrue();
        tenant.AllowsNesting.Should().BeTrue();
        tenant.DisplayOrder.Should().Be(1);
    }

    [Fact]
    public void GetDefinitions_WithoutTenantLevel_ReturnsSystemOnly()
    {
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options).WithoutTenantLevel();

        options.GetDefinitions().Select(d => d.Key).Should().Equal(ScopeLevelKeys.System);
    }

    [Fact]
    public void GetDefinitions_ChildRegisteredBeforeParent_OrdersParentsFirstAndNumbersDisplayOrder()
    {
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options)
            .AddLevel("document", "Document", parentKey: "case", inheritsRoles: true)
            .AddLevel("case", "Case", parentKey: ScopeLevelKeys.Tenant, inheritsRoles: false);

        var definitions = options.GetDefinitions();

        definitions.Select(d => d.Key).Should().Equal("system", "tenant", "case", "document");
        definitions.Select(d => d.DisplayOrder).Should().Equal(0, 1, 2, 3);
    }

    [Fact]
    public void AddLevel_KeepsFlagsAndDescription()
    {
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options)
            .AddLevel("workspace", "Workspace", ScopeLevelKeys.Tenant, inheritsRoles: false, allowsNesting: true, description: "A project",
                membershipRule: MembershipRule.Parent);

        var workspace = options.GetDefinitions().Single(d => d.Key == "workspace");

        workspace.Name.Should().Be("Workspace");
        workspace.ParentKey.Should().Be(ScopeLevelKeys.Tenant);
        workspace.InheritsRoles.Should().BeFalse();
        workspace.AllowsNesting.Should().BeTrue();
        workspace.Description.Should().Be("A project");
        workspace.MembershipRule.Should().Be(MembershipRule.Parent);
    }

    [Fact]
    public void GetDefinitions_MembershipRuleNotGiven_AnyAncestor()
    {
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options).AddLevel("workspace", "Workspace", ScopeLevelKeys.Tenant, inheritsRoles: false);

        options.GetDefinitions().Should().OnlyContain(d => d.MembershipRule == MembershipRule.AnyAncestor);
    }

    [Fact]
    public void Validate_DefaultsAndValidApplicationLevels_Succeeds()
    {
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options)
            .AddLevel("workspace", "Workspace", ScopeLevelKeys.Tenant, inheritsRoles: false)
            .AddLevel("folder-2", "Folder", "workspace", inheritsRoles: true);

        _validator.Validate(null, options).Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("Workspace")]
    [InlineData("2nd")]
    [InlineData("work space")]
    [InlineData("work_space")]
    [InlineData("")]
    public void Validate_InvalidKey_Fails(string key)
    {
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options).AddLevel(key, "Level", ScopeLevelKeys.Tenant, inheritsRoles: false);

        var result = _validator.Validate(null, options);

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("is not valid");
    }

    [Fact]
    public void Validate_KeyLongerThan50_Fails()
    {
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options).AddLevel(new string('a', 51), "Level", ScopeLevelKeys.Tenant, inheritsRoles: false);

        _validator.Validate(null, options).Failed.Should().BeTrue();
    }

    [Theory]
    [InlineData(ScopeLevelKeys.System)]
    [InlineData(ScopeLevelKeys.Tenant)]
    public void Validate_BuiltInKeyRegisteredAgain_Fails(string key)
    {
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options).AddLevel(key, "Again", ScopeLevelKeys.System, inheritsRoles: false);

        var result = _validator.Validate(null, options);

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("built in");
    }

    [Fact]
    public void Validate_DuplicateKey_Fails()
    {
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options)
            .AddLevel("workspace", "Workspace", ScopeLevelKeys.Tenant, inheritsRoles: false)
            .AddLevel("workspace", "Workspace again", ScopeLevelKeys.Tenant, inheritsRoles: false);

        var result = _validator.Validate(null, options);

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("more than once");
    }

    [Fact]
    public void Validate_UnknownParent_Fails()
    {
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options).AddLevel("workspace", "Workspace", "team", inheritsRoles: false);

        var result = _validator.Validate(null, options);

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("'team', which is not registered");
    }

    [Fact]
    public void Validate_ParentTenantWithoutTenantLevel_Fails()
    {
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options)
            .WithoutTenantLevel()
            .AddLevel("workspace", "Workspace", ScopeLevelKeys.Tenant, inheritsRoles: false);

        _validator.Validate(null, options).Failed.Should().BeTrue();
    }

    [Fact]
    public void Validate_WithoutTenantLevelAndLevelUnderSystem_Succeeds()
    {
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options)
            .WithoutTenantLevel()
            .AddLevel("store", "Store", ScopeLevelKeys.System, inheritsRoles: true);

        _validator.Validate(null, options).Succeeded.Should().BeTrue();
        options.GetDefinitions().Select(d => d.Key).Should().Equal("system", "store");
    }

    [Fact]
    public void Validate_ParentCycle_Fails()
    {
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options)
            .AddLevel("alpha", "Alpha", "beta", inheritsRoles: false)
            .AddLevel("beta", "Beta", "alpha", inheritsRoles: false);

        var result = _validator.Validate(null, options);

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("cycle");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_MissingName_Fails(string name)
    {
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options).AddLevel("workspace", name, ScopeLevelKeys.Tenant, inheritsRoles: false);

        var result = _validator.Validate(null, options);

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("needs a name");
    }
}
