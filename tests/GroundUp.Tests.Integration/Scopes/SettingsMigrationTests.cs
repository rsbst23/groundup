using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Scopes;

/// <summary>GU-91: the sample's migrations drop the settings' unused CustomValidatorType column.</summary>
[Collection("ScopeHierarchy")]
public sealed class SettingsMigrationTests
{
    private readonly ScopeHierarchyFixture _fixture;

    public SettingsMigrationTests(ScopeHierarchyFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task SettingDefinitions_AfterTheMigrations_HasNoCustomValidatorTypeColumn()
    {
        await using var context = _fixture.CreateSampleContext();

        var columns = await context.Database
            .SqlQueryRaw<string>(
                "SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_name = 'SettingDefinitions'")
            .ToListAsync();

        columns.Should().Contain("Key").And.NotContain("CustomValidatorType");
    }
}
