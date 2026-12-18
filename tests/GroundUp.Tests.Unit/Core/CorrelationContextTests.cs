using System.Diagnostics;
using GroundUp.Core;
using GroundUp.Core.Diagnostics;
using Microsoft.Extensions.Logging;

namespace GroundUp.Tests.Unit.Core;

/// <summary>
/// <see cref="CorrelationContext"/> and <see cref="BackgroundRun"/> (GU-123): each unit of work has its own correlation ID,
/// awaited calls keep it, and it never leaks to the next unit or to concurrent ones.
/// </summary>
public sealed class CorrelationContextTests
{
    private static string? Current => new CorrelationContext().CorrelationId;

    [Fact]
    public void Begin_SetsTheId_AndDisposingPutsThePreviousBack()
    {
        Assert.Null(Current);

        using (CorrelationContext.Begin("outer"))
        {
            Assert.Equal("outer", Current);
            using (CorrelationContext.Begin("inner"))
            {
                Assert.Equal("inner", Current);
            }

            Assert.Equal("outer", Current);
        }

        Assert.Null(Current);
    }

    [Fact]
    public void Dispose_Twice_DoesNotRestoreTwice()
    {
        using var outer = CorrelationContext.Begin("outer");
        var inner = CorrelationContext.Begin("inner");
        inner.Dispose();
        using (CorrelationContext.Begin("later"))
        {
            inner.Dispose();
            Assert.Equal("later", Current);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Begin_WithoutAnId_Throws(string id)
        => Assert.Throws<ArgumentException>(() => CorrelationContext.Begin(id));

    [Fact]
    public async Task Begin_IsKeptAcrossAwaits_AndConcurrentUnitsKeepTheirOwn()
    {
        async Task<string?[]> Unit(string id)
        {
            using var _ = CorrelationContext.Begin(id);
            var seen = new List<string?> { Current };
            for (var i = 0; i < 5; i++)
            {
                await Task.Delay(1);
                seen.Add(Current);
            }

            return [.. seen];
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Task.Run(() => Unit($"unit-{i}"))));

        for (var i = 0; i < results.Length; i++)
        {
            Assert.All(results[i], seen => Assert.Equal($"unit-{i}", seen));
        }

        Assert.Null(Current);
    }

    [Fact]
    public void BackgroundRun_HasANewIdEachRun_ScopedToTheRun()
    {
        var logger = new ScopeRecordingLogger();
        string first;
        string second;

        using (var run = BackgroundRun.Start(logger, "sweep"))
        {
            first = run.CorrelationId;
            Assert.Equal(first, Current);
        }

        using (var run = BackgroundRun.Start(logger, "sweep"))
        {
            second = run.CorrelationId;
        }

        Assert.NotEqual(first, second);
        Assert.True(Guid.TryParse(first, out _));
        Assert.Null(Current);
        Assert.Equal(2, logger.Scopes.Count);
        Assert.Equal(first, logger.Scopes[0]["CorrelationId"]);
        Assert.Equal("sweep", logger.Scopes[0]["BackgroundRun"]);
        Assert.Equal(0, logger.OpenScopes);
    }

    [Fact]
    public void BackgroundRun_StartsASpanTaggedWithItsId_AndFailMarksIt()
    {
        Activity? span = null;
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == GroundUpTelemetry.BackgroundSourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = a =>
            {
                if (a.DisplayName == "failing work")
                    span = a;
            },
        };
        ActivitySource.AddActivityListener(listener);
        string id;

        using (var run = BackgroundRun.Start(new ScopeRecordingLogger(), "failing work"))
        {
            id = run.CorrelationId;
            run.Fail(new InvalidOperationException("boom"));
        }

        Assert.NotNull(span);
        Assert.Equal(id, span!.GetTagItem(GroundUpTelemetry.Tags.CorrelationId));
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal(typeof(InvalidOperationException).FullName, span.GetTagItem(GroundUpTelemetry.Tags.ErrorType));
    }

    /// <summary>A logger that records the scopes opened on it and how many are open.</summary>
    private sealed class ScopeRecordingLogger : ILogger
    {
        public List<IReadOnlyDictionary<string, object>> Scopes { get; } = [];

        public int OpenScopes { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            Scopes.Add(((IEnumerable<KeyValuePair<string, object>>)state).ToDictionary(p => p.Key, p => p.Value));
            OpenScopes++;
            return new Closer(() => OpenScopes--);
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
        }

        private sealed class Closer(Action close) : IDisposable
        {
            public void Dispose() => close();
        }
    }
}
