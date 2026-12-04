using FluentAssertions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Services.Scopes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Unit.Services.Scopes;

/// <summary>
/// Tests for <see cref="ScopeLevelSeeder"/>: it syncs the registered levels and refreshes the registry.
/// </summary>
public sealed class ScopeLevelSeederTests
{
    private readonly IScopeLevelRepository _repository = Substitute.For<IScopeLevelRepository>();
    private readonly IScopeLevelRegistry _registry = Substitute.For<IScopeLevelRegistry>();
    private readonly ILogger<ScopeLevelSeeder> _logger = Substitute.For<ILogger<ScopeLevelSeeder>>();

    [Fact]
    public void Order_RunsBeforeTheSettingsAndAuthSeeders()
    {
        CreateSeeder(new ScopeLevelOptions()).Order.Should().Be(1);
    }

    [Fact]
    public async Task SeedAsync_SyncsTheRegisteredDefinitionsThenInvalidatesTheRegistry()
    {
        // Arrange
        var options = new ScopeLevelOptions();
        new ScopeLevelBuilder(options).AddLevel("workspace", "Workspace", ScopeLevelKeys.Tenant, inheritsRoles: false);
        IReadOnlyList<ScopeLevelDefinition>? synced = null;
        _repository.SyncAsync(Arg.Do<IReadOnlyList<ScopeLevelDefinition>>(d => synced = d), Arg.Any<CancellationToken>())
            .Returns(new ScopeLevelSyncResult(["workspace"], [], []));

        // Act
        await CreateSeeder(options).SeedAsync();

        // Assert
        synced!.Select(d => d.Key).Should().Equal("system", "tenant", "workspace");
        Received.InOrder(() =>
        {
            _repository.SyncAsync(Arg.Any<IReadOnlyList<ScopeLevelDefinition>>(), Arg.Any<CancellationToken>());
            _registry.Invalidate();
        });
    }

    [Fact]
    public async Task SeedAsync_UnregisteredRows_LogsAWarning()
    {
        _repository.SyncAsync(Arg.Any<IReadOnlyList<ScopeLevelDefinition>>(), Arg.Any<CancellationToken>())
            .Returns(new ScopeLevelSyncResult([], [], ["legacy"]));

        await CreateSeeder(new ScopeLevelOptions()).SeedAsync();

        _logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(state => state.ToString()!.Contains("legacy")),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    private ScopeLevelSeeder CreateSeeder(ScopeLevelOptions options)
        => new(Options.Create(options), _repository, _registry, _logger);
}
