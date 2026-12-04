using GroundUp.Services.Settings;
using GroundUp.Tests.Unit.Services.Settings.TestHelpers;
using GroundUp.Repositories.Settings;
using GroundUp.Tests.Unit.Repositories;

namespace GroundUp.Tests.Unit.Services.Settings;

/// <summary>
/// Unit tests for <see cref="SettingsAdminService"/> level reads. Levels are registered in code
/// (GU-105), so the service only lists them.
/// </summary>
public sealed class SettingsAdminServiceLevelTests : IDisposable
{
    private readonly SettingsTestFixture _fixture;

    public SettingsAdminServiceLevelTests()
    {
        _fixture = new SettingsTestFixture();
    }

    private SettingsAdminService CreateService(TestSettingsDbContext context)
    {
        return new SettingsAdminService(new SettingsAdminRepository(context, SqliteUniqueConstraintDetector.Instance));
    }

    [Fact]
    public async Task GetAllLevelsAsync_ReturnsAllLevels()
    {
        // Arrange
        using var context = _fixture.CreateContext();
        var systemId = await SettingsTestFixture.SeedLevelAsync(context, "System", 0);
        await SettingsTestFixture.SeedLevelAsync(context, "Tenant", 1);
        var service = CreateService(context);

        // Act
        var result = await service.GetAllLevelsAsync();

        // Assert
        Assert.True(result.Success);
        Assert.Equal(2, result.Data!.Count);
        Assert.Equal("System", result.Data[0].Name);
        Assert.Equal("Tenant", result.Data[1].Name);
        Assert.Equal(systemId, result.Data[0].Id);
        Assert.False(string.IsNullOrEmpty(result.Data[0].Key));
    }

    [Fact]
    public async Task GetAllLevelsAsync_EmptyDatabase_ReturnsEmptyList()
    {
        // Arrange
        using var context = _fixture.CreateContext();
        var service = CreateService(context);

        // Act
        var result = await service.GetAllLevelsAsync();

        // Assert
        Assert.True(result.Success);
        Assert.Empty(result.Data!);
    }

    public void Dispose()
    {
        _fixture.Dispose();
    }
}
