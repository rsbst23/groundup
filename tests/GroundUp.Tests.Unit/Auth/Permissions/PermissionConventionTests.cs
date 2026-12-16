using FluentAssertions;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Core.Permissions;
using static GroundUp.Tests.Unit.Auth.Permissions.PermissionDefinitions;

namespace GroundUp.Tests.Unit.Auth.Permissions;

public sealed class PermissionConventionTests
{
    // ---- the key's shape ----

    [Theory]
    [InlineData("auth.members.read")]
    [InlineData("settings.read")]
    [InlineData("settings.below.read")]
    [InlineData("auth.role-policies.create")]
    [InlineData("orders.create")]
    public void IsValidKey_ValidShape_ReturnsTrue(string key)
        => PermissionConvention.IsValidKey(key).Should().BeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("auth")]
    [InlineData("Auth.members.read")]
    [InlineData("auth.Members.read")]
    [InlineData("auth.members.Read")]
    [InlineData("auth.members.read.more")]
    [InlineData("auth..read")]
    [InlineData(".read")]
    [InlineData("auth.-bad.read")]
    [InlineData("auth.bad-.read")]
    [InlineData("auth.role--policies.read")]
    [InlineData("auth.members.re-ad")]
    [InlineData("settings.read-below")]
    [InlineData("auth.scopes.manage-below")]
    [InlineData("auth.members.read ")]
    [InlineData("1auth.members.read")]
    public void IsValidKey_WrongShape_ReturnsFalse(string? key)
        => PermissionConvention.IsValidKey(key).Should().BeFalse();

    [Fact]
    public void Validate_KeyWithBadShape_ReportsTheKeyAndStops()
    {
        var problems = PermissionConvention.Validate(Read("Auth.Members.Read"));

        problems.Should().ContainSingle().Which.Should().StartWith("Auth.Members.Read:").And.Contain("not a valid key");
    }

    [Fact]
    public void Validate_NoKey_ReportsIt()
        => PermissionConvention.Validate(Read(" ")).Should().ContainSingle().Which.Should().Contain("no key");

    // ---- operations ----

    [Theory]
    [InlineData("auth.members.read", PermissionAccessLevel.Read)]
    [InlineData("auth.roles.create", PermissionAccessLevel.Write)]
    [InlineData("auth.roles.update", PermissionAccessLevel.Write)]
    [InlineData("auth.roles.delete", PermissionAccessLevel.Write)]
    [InlineData("auth.invitations.revoke", PermissionAccessLevel.Write)]
    [InlineData("auth.roles.assign", PermissionAccessLevel.PermissionsManagement)]
    [InlineData("auth.scopes.delegate", PermissionAccessLevel.PermissionsManagement)]
    [InlineData("settings.update", PermissionAccessLevel.Write)]
    [InlineData("settings.below.delete", PermissionAccessLevel.Write)]
    public void Validate_FollowsTheConvention_HasNoProblems(string key, PermissionAccessLevel level)
        => PermissionConvention.Validate(Valid(key, level)).Should().BeEmpty();

    [Theory]
    [InlineData("auth.members.manage")]
    [InlineData("auth.invitations.send")]
    [InlineData("auth.roles.write")]
    public void Validate_OperationIsNeitherStandardNorAnExtraVerb_ReportsIt(string key)
    {
        var problems = PermissionConvention.Validate(Valid(key, PermissionAccessLevel.Write));

        problems.Should().ContainSingle().Which.Should().Contain("is not an operation");
    }

    [Fact]
    public void ExtraVerbs_EachHasAReasonAndNoneIsStandard()
    {
        PermissionConvention.ExtraVerbs.Should().NotBeEmpty();
        foreach (var (verb, reason) in PermissionConvention.ExtraVerbs)
        {
            reason.Should().NotBeNullOrWhiteSpace($"'{verb}' needs the reason it is not a standard operation");
            PermissionConvention.StandardOperations.Should().NotContain(verb);
        }
    }

    // ---- access levels ----

    [Theory]
    [InlineData("auth.members.read", PermissionAccessLevel.Write)]
    [InlineData("auth.members.read", PermissionAccessLevel.PermissionsManagement)]
    public void Validate_ReadWithAnotherLevel_ReportsIt(string key, PermissionAccessLevel level)
        => PermissionConvention.Validate(Valid(key, level)).Should().ContainSingle().Which.Should().Contain("access level Read");

    [Theory]
    [InlineData("auth.roles.create")]
    [InlineData("auth.roles.update")]
    [InlineData("auth.roles.delete")]
    [InlineData("auth.invitations.revoke")]
    [InlineData("auth.roles.assign")]
    [InlineData("auth.scopes.delegate")]
    public void Validate_NotReadButLevelRead_ReportsIt(string key)
        => PermissionConvention.Validate(Valid(key, PermissionAccessLevel.Read)).Should().ContainSingle().Which.Should().Contain("only a read permission");

    [Theory]
    [InlineData("auth.roles.assign")]
    [InlineData("auth.scopes.delegate")]
    public void Validate_AssignAndDelegateAsWrite_ReportsIt(string key)
        => PermissionConvention.Validate(Valid(key, PermissionAccessLevel.Write)).Should().ContainSingle().Which.Should().Contain("PermissionsManagement");

    [Theory]
    [InlineData("auth.policies.create")]
    [InlineData("auth.policies.update")]
    [InlineData("auth.policies.delete")]
    [InlineData("auth.role-policies.create")]
    [InlineData("auth.role-policies.delete")]
    public void Validate_EditingWhoMayDoWhatAsWrite_ReportsIt(string key)
        => PermissionConvention.Validate(Valid(key, PermissionAccessLevel.Write)).Should().ContainSingle().Which.Should().Contain("who may do what");

    [Theory]
    [InlineData("auth.policies.create")]
    [InlineData("auth.role-policies.delete")]
    public void Validate_EditingWhoMayDoWhatAsPermissionsManagement_IsAllowed(string key)
        => PermissionConvention.Validate(Valid(key, PermissionAccessLevel.PermissionsManagement)).Should().BeEmpty();

    [Fact]
    public void Validate_WriteOperationAsPermissionsManagement_IsAllowed()
        => PermissionConvention.Validate(Valid("auth.roles.update", PermissionAccessLevel.PermissionsManagement)).Should().BeEmpty();

    // ---- texts ----

    [Fact]
    public void Validate_NameOfFortyCharacters_IsAllowed()
    {
        var definition = Read("auth.members.read") with { Name = new string('N', PermissionConvention.MaxNameLength) };

        PermissionConvention.Validate(definition).Should().BeEmpty();
    }

    [Fact]
    public void Validate_NameOfFortyOneCharacters_ReportsIt()
    {
        var definition = Read("auth.members.read") with { Name = new string('N', PermissionConvention.MaxNameLength + 1) };

        PermissionConvention.Validate(definition).Should().ContainSingle().Which.Should().Contain("Name is 41 characters");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_NoName_ReportsIt(string? name)
        => PermissionConvention.Validate(Read("auth.members.read") with { Name = name! }).Should().ContainSingle().Which.Should().Contain("no Name");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_NoDescription_ReportsIt(string? description)
        => PermissionConvention.Validate(Read("auth.members.read") with { Description = description! }).Should().ContainSingle().Which.Should().Contain("no Description");

    [Fact]
    public void Validate_DescriptionOfSixtyCharacters_IsAllowed()
    {
        var definition = Read("auth.members.read") with { Description = new string('d', PermissionConvention.MinDescriptionLength) };

        PermissionConvention.Validate(definition).Should().BeEmpty();
    }

    [Fact]
    public void Validate_DescriptionOfFiftyNineCharacters_ReportsIt()
    {
        var definition = Read("auth.members.read") with { Description = new string('d', PermissionConvention.MinDescriptionLength - 1) };

        PermissionConvention.Validate(definition).Should().ContainSingle().Which.Should().Contain("Description is 59 characters");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_NoTranslatorNote_ReportsIt(string? note)
        => PermissionConvention.Validate(Read("auth.members.read") with { TranslatorNote = note! }).Should().ContainSingle().Which.Should().Contain("no TranslatorNote");

    // ---- requires, one definition ----

    [Fact]
    public void Validate_RequiresItself_ReportsIt()
        => PermissionConvention.Validate(Read("auth.members.read", "auth.members.read")).Should().ContainSingle().Which.Should().Contain("requires itself");

    [Fact]
    public void Validate_RequiresABadKey_ReportsIt()
        => PermissionConvention.Validate(Read("auth.members.read", "Not A Key")).Should().ContainSingle().Which.Should().Contain("not a valid key");

    [Fact]
    public void Validate_RequiresTheSameKeyTwice_ReportsIt()
        => PermissionConvention.Validate(Valid("auth.members.delete", PermissionAccessLevel.Write, "auth.members.read", "auth.members.read"))
            .Should().ContainSingle().Which.Should().Contain("more than once");

    [Fact]
    public void Validate_RequiresIsNull_ReportsIt()
        => PermissionConvention.Validate(Read("auth.members.read") with { Requires = null! }).Should().ContainSingle().Which.Should().Contain("Requires is null");

    [Fact]
    public void Validate_SeveralProblems_ReportsEachWithItsKey()
    {
        var definition = new PermissionDefinition("auth.members.read", "", "short", "", PermissionAccessLevel.Write, []);

        var problems = PermissionConvention.Validate(definition);

        problems.Should().HaveCount(4).And.OnlyContain(p => p.StartsWith("auth.members.read:"));
    }

    // ---- a whole set ----

    [Fact]
    public void ValidateAll_SoundSet_HasNoProblems()
    {
        var set = new[]
        {
            Read("auth.members.read"),
            Valid("auth.members.delete", PermissionAccessLevel.Write, "auth.members.read"),
            Valid("auth.roles.assign", PermissionAccessLevel.PermissionsManagement, "auth.members.read", "auth.members.delete")
        };

        PermissionConvention.ValidateAll(set).Should().BeEmpty();
    }

    [Fact]
    public void ValidateAll_EmptySet_HasNoProblems()
        => PermissionConvention.ValidateAll([]).Should().BeEmpty();

    [Fact]
    public void ValidateAll_KeyDefinedTwice_ReportsItOnce()
    {
        var problems = PermissionConvention.ValidateAll([Read("auth.members.read"), Read("auth.members.read")]);

        problems.Should().ContainSingle().Which.Should().Be("auth.members.read: defined more than once.");
    }

    [Fact]
    public void ValidateAll_SameKeyInAnotherCase_IsADuplicate()
    {
        var problems = PermissionConvention.ValidateAll([Read("auth.members.read"), Read("AUTH.members.read")]);

        problems.Should().Contain(p => p.Contains("defined more than once"));
    }

    [Fact]
    public void ValidateAll_RequiresAKeyNobodyDefines_NamesIt()
    {
        var problems = PermissionConvention.ValidateAll([Valid("auth.members.delete", PermissionAccessLevel.Write, "auth.members.read")]);

        problems.Should().ContainSingle().Which.Should().Be("auth.members.delete: requires 'auth.members.read', which no provider defines.");
    }

    [Fact]
    public void ValidateAll_TwoKeysRequireEachOther_ReportsTheCycleWithItsPath()
    {
        var problems = PermissionConvention.ValidateAll([
            Valid("auth.a.update", PermissionAccessLevel.Write, "auth.b.update"),
            Valid("auth.b.update", PermissionAccessLevel.Write, "auth.a.update")
        ]);

        problems.Should().ContainSingle().Which.Should().Contain("cycle: auth.a.update -> auth.b.update -> auth.a.update");
    }

    [Fact]
    public void ValidateAll_ThreeKeysInACycle_ReportsItOnce()
    {
        var problems = PermissionConvention.ValidateAll([
            Valid("auth.a.update", PermissionAccessLevel.Write, "auth.b.update"),
            Valid("auth.b.update", PermissionAccessLevel.Write, "auth.c.update"),
            Valid("auth.c.update", PermissionAccessLevel.Write, "auth.a.update")
        ]);

        problems.Should().ContainSingle().Which.Should().Contain("cycle: auth.a.update -> auth.b.update -> auth.c.update -> auth.a.update");
    }

    [Fact]
    public void ValidateAll_ASharedRequirementIsNotACycle()
    {
        // Both need read; read is reached twice, which is a diamond and not a loop
        var problems = PermissionConvention.ValidateAll([
            Read("auth.a.read"),
            Valid("auth.a.update", PermissionAccessLevel.Write, "auth.a.read"),
            Valid("auth.a.delete", PermissionAccessLevel.Write, "auth.a.read", "auth.a.update")
        ]);

        problems.Should().BeEmpty();
    }

    [Fact]
    public void ValidateAll_RequiresItself_IsReportedOnceAndNotAsACycle()
    {
        var problems = PermissionConvention.ValidateAll([Read("auth.members.read", "auth.members.read")]);

        problems.Should().ContainSingle().Which.Should().Contain("requires itself");
    }

    [Fact]
    public void ValidateAll_ProblemsOfEveryDefinition_AreAllReported()
    {
        var problems = PermissionConvention.ValidateAll([
            Read("auth.members.read") with { Name = "" },
            Read("auth.roles.read") with { TranslatorNote = "" }
        ]);

        problems.Should().HaveCount(2);
    }

    [Fact]
    public void ValidateAll_Null_Throws()
        => FluentActions.Invoking(() => PermissionConvention.ValidateAll(null!)).Should().Throw<ArgumentNullException>();
}
