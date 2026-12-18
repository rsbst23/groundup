using System.Diagnostics;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Diagnostics;
using GroundUp.Core.Results;
using GroundUp.Tests.Common.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// Each cleanup sweep is a background run (GU-123): its own correlation ID on its log lines, a span named after it, and a
/// failed span when the sweep fails, with the next sweep unaffected.
/// </summary>
public sealed class AuthFlowStateCleanupSweeperRunTests
{
    private readonly IAuthFlowStateRepository _repository = Substitute.For<IAuthFlowStateRepository>();
    private readonly CapturingLoggerProvider _logs = new();

    private AuthFlowStateCleanupSweeper CreateSweeper()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_repository);
        var options = Substitute.For<IOptionsMonitor<AuthOptions>>();
        options.CurrentValue.Returns(new AuthOptions());
        var factory = LoggerFactory.Create(b => b.AddProvider(_logs).SetMinimumLevel(LogLevel.Debug));
        return new AuthFlowStateCleanupSweeper(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), options, factory.CreateLogger<AuthFlowStateCleanupSweeper>());
    }

    [Fact]
    public async Task SweepOnceAsync_EachSweep_HasACorrelationIdOfItsOwn()
    {
        _repository.MarkExpiredOlderThanAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(OperationResult<int>.Ok(2));
        _repository.DeleteTerminalOlderThanAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(OperationResult<int>.Ok(0));
        var sweeper = CreateSweeper();

        Assert.True(await sweeper.SweepOnceAsync(CancellationToken.None));
        Assert.True(await sweeper.SweepOnceAsync(CancellationToken.None));

        var ids = _logs.All.Select(l => l["CorrelationId"]).ToList();
        Assert.Equal(2, ids.Count);
        Assert.All(ids, id => Assert.True(Guid.TryParse(id, out _)));
        Assert.NotEqual(ids[0], ids[1]);
        Assert.All(_logs.All, l => Assert.Equal("AuthFlowState sweep", l["BackgroundRun"]));
    }

    [Fact]
    public async Task SweepOnceAsync_AFailingSweep_MarksItsSpan_LogsWithItsId_AndKeepsTheLoopGoing()
    {
        _repository.MarkExpiredOlderThanAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns<Task<OperationResult<int>>>(_ => throw new InvalidOperationException("database down"));
        using var spans = new ActivityCapture(GroundUpTelemetry.BackgroundSourceName);

        var keepGoing = await CreateSweeper().SweepOnceAsync(CancellationToken.None);

        Assert.True(keepGoing);
        var line = Assert.Single(_logs.All, l => l.Level == LogLevel.Error);
        var span = Assert.Single(spans.All, a => a.GetTagItem(GroundUpTelemetry.Tags.CorrelationId) as string == line["CorrelationId"]);
        Assert.Equal("AuthFlowState sweep", span.DisplayName);
        Assert.Equal(ActivityStatusCode.Error, span.Status);
    }

    [Fact]
    public async Task SweepOnceAsync_WhenTheHostStops_EndsTheLoop()
    {
        _repository.MarkExpiredOlderThanAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns<Task<OperationResult<int>>>(_ => throw new OperationCanceledException());

        Assert.False(await CreateSweeper().SweepOnceAsync(CancellationToken.None));
    }
}
