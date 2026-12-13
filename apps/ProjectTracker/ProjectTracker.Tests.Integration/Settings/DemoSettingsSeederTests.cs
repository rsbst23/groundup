using FluentAssertions;
using GroundUp.Core.Entities.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Dev;
using ProjectTracker.Tests.Integration.Fixtures;

namespace ProjectTracker.Tests.Integration.Settings;

/// <summary>GU-91: the demo settings, on Postgres: every kind, three levels, seeded once.</summary>
[Collection("Api")]
public sealed class DemoSettingsSeederTests
{
    private readonly ProjectTrackerApiFactory _factory;

    public DemoSettingsSeederTests(ProjectTrackerApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SeedAsync_Twice_EveryDemoSettingOnceAtThreeLevels()
    {
        for (var run = 0; run < 2; run++)
        {
            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ProjectTrackerDbContext>();
            await new DemoSettingsSeeder(context, NullLogger<DemoSettingsSeeder>.Instance).SeedAsync();
        }

        using var read = _factory.Services.CreateScope();
        var demo = await read.ServiceProvider.GetRequiredService<ProjectTrackerDbContext>().Set<SettingDefinition>()
            .Include(d => d.AllowedLevels)
            .Include(d => d.Options)
            .Include(d => d.Group)
            .Where(d => d.Key.StartsWith("demo."))
            .ToListAsync();

        demo.Should().HaveCount(12);
        demo.Should().OnlyContain(d => d.AllowedLevels.Count == 3 && d.Group!.Key == DemoSettingsSeeder.GroupKey);
        demo.Single(d => d.Key == "demo.channels").Should().Match<SettingDefinition>(d => d.AllowMultiple && d.Options.Count == 3);
        demo.Single(d => d.Key == "demo.api-key").IsSecret.Should().BeTrue();
        demo.Single(d => d.Key == "demo.locked").IsReadOnly.Should().BeTrue();
        demo.Select(d => d.DataType).Distinct().Should().HaveCount(8, "one of each data type");
    }
}