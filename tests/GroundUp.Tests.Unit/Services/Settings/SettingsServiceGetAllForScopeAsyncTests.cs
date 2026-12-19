using FluentAssertions;
using GroundUp.Core.Enums;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Unit.Services.Settings.TestHelpers;

namespace GroundUp.Tests.Unit.Services.Settings;

public sealed class SettingsServiceGetAllForScopeAsyncTests : IDisposable
{
    private readonly SettingsTestFixture _fixture = new();

    [Fact]
    public async Task GetAllForScopeAsync_ResolvesAllDefinitions()
    {
        // Arrange
        using var context = _fixture.CreateContext();
        var levelId = await SettingsTestFixture.SeedLevelAsync(context, "System");

        await SettingsTestFixture.SeedDefinitionAsync(context,
            key: "Setting1",
            dataType: SettingDataType.String,
            defaultValue: "default1",
            allowedLevelIds: levelId);

        await SettingsTestFixture.SeedDefinitionAsync(context,
            key: "Setting2",
            dataType: SettingDataType.Int,
            defaultValue: "42",
            allowedLevelIds: levelId);

        var service = _fixture.CreateService(context);
        var scopeChain = new List<SettingScopeEntry> { new(levelId, ScopeIds.System) };

        // Act
        var result = await service.GetAllForScopeAsync(scopeChain);

        // Assert
        result.Success.Should().BeTrue();
        result.Data.Should().HaveCount(2);
        result.Data!.Select(r => r.Definition.Key).Should().Contain("Setting1");
        result.Data!.Select(r => r.Definition.Key).Should().Contain("Setting2");
    }

    [Fact]
    public async Task GetAllForScopeAsync_IsInheritedFalse_WhenValueFromFirstScopeEntry()
    {
        // Arrange
        using var context = _fixture.CreateContext();
        var tenantLevelId = await SettingsTestFixture.SeedLevelAsync(context, "Tenant");
        var systemLevelId = await SettingsTestFixture.SeedLevelAsync(context, "System");

        var definition = await SettingsTestFixture.SeedDefinitionAsync(context,
            key: "DirectSetting",
            dataType: SettingDataType.String,
            defaultValue: "default",
            allowedLevelIds: new[] { tenantLevelId, systemLevelId });

        var tenantScopeId = Guid.NewGuid();
        await SettingsTestFixture.SeedValueAsync(context, definition.Id, tenantLevelId, tenantScopeId, "tenant_value");

        var service = _fixture.CreateService(context);
        var scopeChain = new List<SettingScopeEntry>
        {
            new(tenantLevelId, tenantScopeId),
            new(systemLevelId, ScopeIds.System)
        };

        // Act
        var result = await service.GetAllForScopeAsync(scopeChain);

        // Assert
        result.Success.Should().BeTrue();
        var resolved = result.Data!.First(r => r.Definition.Key == "DirectSetting");
        resolved.IsInherited.Should().BeFalse();
        resolved.EffectiveValue.Should().Be("tenant_value");
    }

    [Fact]
    public async Task GetAllForScopeAsync_IsInheritedTrue_WhenValueFromHigherLevel()
    {
        // Arrange
        using var context = _fixture.CreateContext();
        var tenantLevelId = await SettingsTestFixture.SeedLevelAsync(context, "Tenant");
        var systemLevelId = await SettingsTestFixture.SeedLevelAsync(context, "System");

        var definition = await SettingsTestFixture.SeedDefinitionAsync(context,
            key: "InheritedSetting",
            dataType: SettingDataType.String,
            defaultValue: "default",
            allowedLevelIds: new[] { tenantLevelId, systemLevelId });

        // Value only at system level (second in scope chain)
        await SettingsTestFixture.SeedValueAsync(context, definition.Id, systemLevelId, null, "system_value");

        var service = _fixture.CreateService(context);
        var scopeChain = new List<SettingScopeEntry>
        {
            new(tenantLevelId, Guid.NewGuid()),
            new(systemLevelId, ScopeIds.System)
        };

        // Act
        var result = await service.GetAllForScopeAsync(scopeChain);

        // Assert
        result.Success.Should().BeTrue();
        var resolved = result.Data!.First(r => r.Definition.Key == "InheritedSetting");
        resolved.IsInherited.Should().BeTrue();
        resolved.EffectiveValue.Should().Be("system_value");
    }

    [Fact]
    public async Task GetAllForScopeAsync_MasksSecretValues()
    {
        // Arrange
        using var context = _fixture.CreateContext();
        var levelId = await SettingsTestFixture.SeedLevelAsync(context, "System");

        var definition = await SettingsTestFixture.SeedDefinitionAsync(context,
            key: "SecretSetting",
            dataType: SettingDataType.String,
            isSecret: true,
            allowedLevelIds: levelId);

        await SettingsTestFixture.SeedValueAsync(context, definition.Id, levelId, null, "super_secret");

        var service = _fixture.CreateService(context);
        var scopeChain = new List<SettingScopeEntry> { new(levelId, ScopeIds.System) };

        // Act
        var result = await service.GetAllForScopeAsync(scopeChain);

        // Assert
        result.Success.Should().BeTrue();
        var resolved = result.Data!.First(r => r.Definition.Key == "SecretSetting");
        resolved.EffectiveValue.Should().Be("***REDACTED***");
    }

    [Theory]
    [InlineData("", "")]
    [InlineData(null, null)]
    public async Task GetAllForScopeAsync_SecretWithAnEmptyDefaultAndNoValue_IsNotSet(string? defaultValue, string? expected)
    {
        // auth.enterprise.smtp-password: a secret whose default is empty showed as "Set (secret)"
        using var context = _fixture.CreateContext();
        var levelId = await SettingsTestFixture.SeedLevelAsync(context, "System");
        await SettingsTestFixture.SeedDefinitionAsync(context,
            key: "EmptySecret",
            dataType: SettingDataType.String,
            defaultValue: defaultValue,
            isSecret: true,
            allowedLevelIds: levelId);
        var service = _fixture.CreateService(context);

        var result = await service.GetAllForScopeAsync([new SettingScopeEntry(levelId, ScopeIds.System)]);

        result.Success.Should().BeTrue();
        result.Data!.Single(r => r.Definition.Key == "EmptySecret").EffectiveValue.Should().Be(expected);
    }

    [Fact]
    public async Task GetAllForScopeAsync_SecretSetToEmpty_IsNotSet()
    {
        using var context = _fixture.CreateContext();
        var levelId = await SettingsTestFixture.SeedLevelAsync(context, "System");
        var definition = await SettingsTestFixture.SeedDefinitionAsync(context,
            key: "ClearedSecret",
            dataType: SettingDataType.String,
            isSecret: true,
            allowedLevelIds: levelId);
        await SettingsTestFixture.SeedValueAsync(context, definition.Id, levelId, null, "");
        var service = _fixture.CreateService(context);

        var result = await service.GetAllForScopeAsync([new SettingScopeEntry(levelId, ScopeIds.System)]);

        result.Data!.Single(r => r.Definition.Key == "ClearedSecret").EffectiveValue.Should().BeEmpty();
    }

    public void Dispose() => _fixture.Dispose();
}
