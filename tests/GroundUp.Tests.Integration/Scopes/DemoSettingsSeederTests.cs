using FluentAssertions;
using GroundUp.Core.Entities.Settings;
using ProjectTracker.Api.Dev;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace GroundUp.Tests.Integration.Scopes;

/// <summary>GU-91: the sample's demo settings, on Postgres: every kind, three levels, seeded once.</summary>
[Collection("ScopeHierarchy")]
public sealed class DemoSettingsSeederTests
{
    private readonly ScopeHierarchyFixture _fixture;

    public DemoSettingsSeederTests(ScopeHierarchyFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task SeedAsync_Twice_EveryDemoSettingOnceAtThreeLevels()
    {
        for (var run = 0; run < 2; run++)
        {
            await using var context = _fixture.CreateSampleContext();
            await new DemoSettingsSeeder(context, NullLogger<DemoSettingsSeeder>.Instance).SeedAsync();
        }

        await using var read = _fixture.CreateSampleContext();
        var demo = await read.Set<SettingDefinition>()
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
