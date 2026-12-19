using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Data.Postgres.Seeders;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Entities.Settings;
using GroundUp.Core.Enums;
using GroundUp.Data.Abstractions;
using GroundUp.Core.Entities.Scopes;
using GroundUp.Data.Postgres;
using GroundUp.Repositories.Scopes;
using GroundUp.Services.Scopes;
using GroundUp.Services.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GroundUp.Tests.Integration.Auth.ClientKeys;

/// <summary>
/// GU-143 Requirement 1: the client key settings are seeded at System with their defaults, and values outside what
/// the keys can use are refused. Nothing is written, so other tests see the defaults.
/// </summary>
[Collection("AuthFlow")]
public sealed class ClientKeySettingsTests : AuthFlowTestBase, IAsyncLifetime
{
    private Guid _systemLevelId;

    public ClientKeySettingsTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    public async Task InitializeAsync()
    {
        // The fixture removes hosted services, so the seeders do not run on startup
        using var scope = Fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GroundUpDbContext>();
        await new ScopeLevelRepository(db, new PostgresUniqueConstraintDetector()).SyncAsync(new ScopeLevelOptions().GetDefinitions());
        await new DefaultAuthSettingsSeeder(scope.ServiceProvider.GetRequiredService<ISettingsService>(), NullLogger<DefaultAuthSettingsSeeder>.Instance).SeedAsync();
        _systemLevelId = (await db.Set<ScopeLevel>().AsNoTracking().SingleAsync(l => l.Name == "System")).Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Seeded_WithTheirDefaults()
    {
        using var scope = Fixture.Services.CreateScope();
        var settings = Settings(scope.ServiceProvider);

        (await settings.GetAsync<string>(ClientKeySettingKeys.Provider)).Data.Should().Be("database");
        (await settings.GetAsync<string>(ClientKeySettingKeys.Algorithm)).Data.Should().Be("ES256");
        (await settings.GetAsync<int>(ClientKeySettingKeys.RotationDays)).Data.Should().Be(90);
        (await settings.GetAsync<int>(ClientKeySettingKeys.WarningDays)).Data.Should().Be(14);
    }

    [Theory]
    [InlineData(ClientKeySettingKeys.Algorithm, "RS256")]
    [InlineData(ClientKeySettingKeys.Algorithm, "es256")]
    [InlineData(ClientKeySettingKeys.Algorithm, "none")]
    [InlineData(ClientKeySettingKeys.Provider, "AWS KMS")]
    [InlineData(ClientKeySettingKeys.RotationDays, "6")]
    [InlineData(ClientKeySettingKeys.RotationDays, "366")]
    [InlineData(ClientKeySettingKeys.WarningDays, "0")]
    [InlineData(ClientKeySettingKeys.WarningDays, "91")]
    public async Task SetAsync_AValueTheKeysCannotUse_Refused(string key, string value)
    {
        using var scope = Fixture.Services.CreateScope();

        var result = await Settings(scope.ServiceProvider).SetAsync(key, value, _systemLevelId, null);

        result.Success.Should().BeFalse($"{key}={value}");
        result.StatusCode.Should().Be(400);
    }

    [Fact]
    public async Task RetiredSecretSettings_AreRemoved_WithTheirValues()
    {
        // A deployment set up before GU-143: both secret settings, with encrypted values (G16)
        using var scope = Fixture.Services.CreateScope();
        var settings = Settings(scope.ServiceProvider);
        foreach (var key in RetiredClientSecretSettingsSeeder.RetiredKeys)
        {
            (await settings.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
                Key: key, DataType: SettingDataType.String, DefaultValue: null!, DisplayName: key, Description: "old",
                Category: null, GroupKey: "groundup.setup", GroupDisplayName: "Setup", AllowedLevelKeys: ["system"],
                IsSecret: true, IsEncrypted: true))).Success.Should().BeTrue();
            (await settings.SetAsync(key, "old-secret", _systemLevelId, null)).Success.Should().BeTrue();
        }

        var db = scope.ServiceProvider.GetRequiredService<GroundUpDbContext>();
        var definitionIds = await db.Set<SettingDefinition>().AsNoTracking()
            .Where(d => RetiredClientSecretSettingsSeeder.RetiredKeys.Contains(d.Key)).Select(d => d.Id).ToListAsync();
        definitionIds.Should().HaveCount(2);
        (await db.Set<SettingValue>().AsNoTracking().CountAsync(v => definitionIds.Contains(v.SettingDefinitionId))).Should().Be(2);

        var seeder = new RetiredClientSecretSettingsSeeder(
            scope.ServiceProvider.GetRequiredService<ISettingsAdminRepository>(), NullLogger<RetiredClientSecretSettingsSeeder>.Instance);
        await seeder.SeedAsync();
        await seeder.SeedAsync();

        (await db.Set<SettingDefinition>().AsNoTracking().CountAsync(d => RetiredClientSecretSettingsSeeder.RetiredKeys.Contains(d.Key)))
            .Should().Be(0);
        (await db.Set<SettingValue>().AsNoTracking().CountAsync(v => definitionIds.Contains(v.SettingDefinitionId)))
            .Should().Be(0, "the values go with their definitions");
    }

    /// <summary>The concrete service with the allow-all authorizer: authorization is covered elsewhere.</summary>
    private static ISettingsService Settings(IServiceProvider provider)
        => ActivatorUtilities.CreateInstance<SettingsService>(provider, new AllowAllSettingsAuthorizer());
}
