using FluentAssertions;
using GroundUp.Auth.Data.Postgres.Seeders;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Results;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Seeders;

/// <summary>
/// Unit tests for <see cref="DefaultAuthSettingsSeeder"/>.
/// Uses NSubstitute mocks since the seeder requires the full settings infrastructure
/// (GroundUpDbContext with settings tables) which is not available in the auth integration tests.
/// </summary>
public sealed class DefaultAuthSettingsSeederTests
{
    private readonly ISettingsService _settingsService;
    private readonly DefaultAuthSettingsSeeder _sut;

    public DefaultAuthSettingsSeederTests()
    {
        _settingsService = Substitute.For<ISettingsService>();
        var logger = Substitute.For<ILogger<DefaultAuthSettingsSeeder>>();

        _settingsService.EnsureDefinitionAsync(
            Arg.Any<EnsureSettingDefinitionRequest>(),
            Arg.Any<CancellationToken>())
            .Returns(OperationResult<SettingDefinitionDto>.Ok(null!));

        _sut = new DefaultAuthSettingsSeeder(_settingsService, logger);
    }

    [Fact]
    public async Task SeedAsync_CallsEnsureDefinitionAsync_ExactlyTwentyTimes()
    {
        // Act
        await _sut.SeedAsync();

        // Assert: ten auth settings and six for enterprise organizations (GU-69)
        await _settingsService.Received(20).EnsureDefinitionAsync(
            Arg.Any<EnsureSettingDefinitionRequest>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeedAsync_CreatesTokenLifetimeSetting_WithBoundsAndSystemAndTenantLevels()
    {
        // Act
        await _sut.SeedAsync();

        // Assert
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r =>
                r.Key == "auth.session.token-lifetime-minutes"
                && r.DataType == GroundUp.Core.Enums.SettingDataType.Int
                && r.DefaultValue == "15"
                && r.MinValue == "2"
                && r.MaxValue == "120"
                && r.GroupDisplayName == "Security > Sessions"
                && r.AllowedLevelKeys.SequenceEqual(new[] { "system", "tenant" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeedAsync_CreatesAbsoluteLifetimeSetting_WithBoundsAndSystemAndTenantLevels()
    {
        // Act
        await _sut.SeedAsync();

        // Assert
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r =>
                r.Key == "auth.session.absolute-lifetime-minutes"
                && r.DataType == GroundUp.Core.Enums.SettingDataType.Int
                && r.DefaultValue == "480"
                && r.MinValue == "10"
                && r.MaxValue == "1440"
                && r.GroupDisplayName == "Security > Sessions"
                && r.AllowedLevelKeys.SequenceEqual(new[] { "system", "tenant" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeedAsync_CreatesDefaultDomainSetting()
    {
        // Act
        await _sut.SeedAsync();

        // Assert
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r =>
                r.Key == "auth.application.default-domain"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeedAsync_CreatesSharedRealmNameSetting()
    {
        // Act
        await _sut.SeedAsync();

        // Assert
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r =>
                r.Key == "auth.keycloak.shared-realm-name"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeedAsync_CreatesPublicBaseUrlSetting()
    {
        // Act
        await _sut.SeedAsync();

        // Assert
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r =>
                r.Key == "auth.keycloak.public-base-url"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeedAsync_CreatesDefaultTenantSlugSetting()
    {
        // Act
        await _sut.SeedAsync();

        // Assert
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r =>
                r.Key == "auth.application.default-tenant-slug"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeedAsync_NoLongerDefinesTheDefaultRoleSetting()
    {
        // Act
        await _sut.SeedAsync();

        // Assert: the default role is Tenant.DefaultRoleId since GU-95
        await _settingsService.DidNotReceive().EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r => r.Key == "auth.application.default-role"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeedAsync_CreatesTheInvitationSettings()
    {
        // Act
        await _sut.SeedAsync();

        // Assert
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r =>
                r.Key == GroundUp.Auth.Core.InvitationSettingKeys.LifetimeHours
                && r.DefaultValue == "168" && r.MinValue == "1" && r.MaxValue == "720"
                && r.AllowedLevelKeys.SequenceEqual(new[] { "system", "tenant" })),
            Arg.Any<CancellationToken>());
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r =>
                r.Key == GroundUp.Auth.Core.InvitationSettingKeys.AcceptUrl && r.DefaultValue == ""
                && r.AllowedLevelKeys.SequenceEqual(new[] { "system" })),
            Arg.Any<CancellationToken>());
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r =>
                r.Key == GroundUp.Auth.Core.InvitationSettingKeys.RequireVerifiedEmail && r.DefaultValue == "false"
                && r.AllowedLevelKeys.SequenceEqual(new[] { "system" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeedAsync_CreatesSignupCreatesOrgSetting()
    {
        // Act
        await _sut.SeedAsync();

        // Assert
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r =>
                r.Key == "auth.application.signup-creates-org"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeedAsync_SecondRun_IsIdempotent()
    {
        // Act — run twice
        await _sut.SeedAsync();
        await _sut.SeedAsync();

        // Assert — 40 total calls (20 per run), all succeed without error
        await _settingsService.Received(40).EnsureDefinitionAsync(
            Arg.Any<EnsureSettingDefinitionRequest>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeedAsync_CreatesTheEnterpriseSettings_AtSystemOnly()
    {
        await _sut.SeedAsync();

        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r => r.Key == "auth.enterprise.creation" && r.DefaultValue == "system-admins"
                && System.Text.RegularExpressions.Regex.IsMatch("verified-users", r.RegexPattern!)
                && !System.Text.RegularExpressions.Regex.IsMatch("everyone", r.RegexPattern!)
                && r.AllowedLevelKeys.SequenceEqual(new[] { "system" })),
            Arg.Any<CancellationToken>());
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r => r.Key == "auth.enterprise.max-organizations" && r.DefaultValue == "50"),
            Arg.Any<CancellationToken>());
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r => r.Key == "auth.enterprise.max-per-creator" && r.DefaultValue == "1"),
            Arg.Any<CancellationToken>());
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r => r.Key == "auth.enterprise.password-min-length"
                && r.DefaultValue == "15" && r.MinValue == "8" && r.MaxValue == "128"),
            Arg.Any<CancellationToken>());
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r => r.Key == "auth.enterprise.smtp-password" && r.IsSecret && r.IsEncrypted),
            Arg.Any<CancellationToken>());
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r => r.Key == "auth.application.public-url"
                && System.Text.RegularExpressions.Regex.IsMatch("http://localhost:5173", r.RegexPattern!)
                && !System.Text.RegularExpressions.Regex.IsMatch("https://example.com/app", r.RegexPattern!)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeedAsync_CreatesTheClientKeySettings_AtSystemOnly()
    {
        await _sut.SeedAsync();

        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r => r.Key == "auth.client-keys.provider" && r.DefaultValue == "database"
                && r.AllowedLevelKeys.SequenceEqual(new[] { "system" })),
            Arg.Any<CancellationToken>());
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r => r.Key == "auth.client-keys.algorithm" && r.DefaultValue == "ES256"
                && System.Text.RegularExpressions.Regex.IsMatch("PS256", r.RegexPattern!)
                && !System.Text.RegularExpressions.Regex.IsMatch("RS256", r.RegexPattern!)),
            Arg.Any<CancellationToken>());
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r => r.Key == "auth.client-keys.rotation-days"
                && r.DefaultValue == "90" && r.MinValue == "7" && r.MaxValue == "365"),
            Arg.Any<CancellationToken>());
        await _settingsService.Received(1).EnsureDefinitionAsync(
            Arg.Is<EnsureSettingDefinitionRequest>(r => r.Key == "auth.client-keys.warning-days"
                && r.DefaultValue == "14" && r.MinValue == "1" && r.MaxValue == "90"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Order_Returns30()
    {
        _sut.Order.Should().Be(30);
    }
}
