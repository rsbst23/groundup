using System.Diagnostics;
using GroundUp.Core.Diagnostics;
using GroundUp.Events;
using GroundUp.Tests.Common.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GroundUp.Tests.Unit.Events;

/// <summary>
/// The event bus in traces (GU-123): a span per publish and one per handler under it, named after the event type as
/// people write it; a failing handler's span is marked failed and its log line names the event.
/// </summary>
public sealed class EventBusTelemetryTests
{
    private sealed record OrderPlaced : BaseEvent;

    private sealed class Recorder : IEventHandler<OrderPlaced>
    {
        public Task HandleAsync(OrderPlaced @event, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class Failing : IEventHandler<OrderPlaced>
    {
        public Task HandleAsync(OrderPlaced @event, CancellationToken cancellationToken = default) => throw new InvalidOperationException("boom");
    }

    private static (InProcessEventBus Bus, CapturingLoggerProvider Logs) CreateBus(params Type[] handlers)
    {
        var services = new ServiceCollection();
        foreach (var handler in handlers)
            services.AddSingleton(typeof(IEventHandler<OrderPlaced>), handler);
        var logs = new CapturingLoggerProvider();
        using var factory = LoggerFactory.Create(b => b.AddProvider(logs));
        return (new InProcessEventBus(services.BuildServiceProvider(), factory.CreateLogger<InProcessEventBus>()), logs);
    }

    [Fact]
    public void DisplayName_WritesGenericTypesAsPeopleDo()
    {
        Assert.Equal("OrderPlaced", GroundUpTelemetry.DisplayName(typeof(OrderPlaced)));
        Assert.Equal("EntityCreatedEvent<OrderPlaced>", GroundUpTelemetry.DisplayName(typeof(EntityCreatedEvent<OrderPlaced>)));
        Assert.Equal("Dictionary<String, List<Int32>>", GroundUpTelemetry.DisplayName(typeof(Dictionary<string, List<int>>)));
    }

    [Fact]
    public async Task PublishAsync_RecordsAPublishSpan_WithAHandleSpanPerHandlerUnderIt()
    {
        using var spans = new ActivityCapture(GroundUpTelemetry.EventsSourceName);
        var (bus, _) = CreateBus(typeof(Recorder), typeof(Recorder));
        var @event = new OrderPlaced();

        await bus.PublishAsync(@event);

        var mine = spans.All.Where(a => a.GetTagItem(GroundUpTelemetry.Tags.EventId) as string == @event.EventId.ToString()
            || a.Parent?.GetTagItem(GroundUpTelemetry.Tags.EventId) as string == @event.EventId.ToString()).ToList();
        var publish = Assert.Single(mine, a => a.DisplayName == "publish OrderPlaced");
        Assert.Equal("OrderPlaced", publish.GetTagItem(GroundUpTelemetry.Tags.EventType));
        var handles = mine.Where(a => a.DisplayName == "handle OrderPlaced").ToList();
        Assert.Equal(2, handles.Count);
        Assert.All(handles, h =>
        {
            Assert.Equal(publish.SpanId, h.ParentSpanId);
            Assert.Equal("Recorder", h.GetTagItem(GroundUpTelemetry.Tags.HandlerType));
            Assert.Equal(ActivityStatusCode.Unset, h.Status);
        });
    }

    [Fact]
    public async Task PublishAsync_AFailingHandler_MarksItsSpan_AndTheNextHandlerStillRuns()
    {
        using var spans = new ActivityCapture(GroundUpTelemetry.EventsSourceName);
        var (bus, logs) = CreateBus(typeof(Failing), typeof(Recorder));
        var @event = new OrderPlaced();

        await bus.PublishAsync(@event);

        var publish = Assert.Single(spans.All, a => a.GetTagItem(GroundUpTelemetry.Tags.EventId) as string == @event.EventId.ToString());
        var handles = spans.All.Where(a => a.ParentSpanId == publish.SpanId).ToList();
        var failed = Assert.Single(handles, h => h.Status == ActivityStatusCode.Error);
        Assert.Equal("Failing", failed.GetTagItem(GroundUpTelemetry.Tags.HandlerType));
        Assert.Equal(typeof(InvalidOperationException).FullName, failed.GetTagItem(GroundUpTelemetry.Tags.ErrorType));
        Assert.Contains(handles, h => h.Status == ActivityStatusCode.Unset);
        var line = Assert.Single(logs.All, l => l.Level == LogLevel.Error);
        Assert.Equal("Failing", line["HandlerType"]);
        Assert.Equal("OrderPlaced", line["EventType"]);
    }

    [Fact]
    public async Task PublishAsync_WithoutAListener_RecordsNothing_AndStillRunsTheHandlers()
    {
        var (bus, logs) = CreateBus(typeof(Failing));

        await bus.PublishAsync(new OrderPlaced());

        Assert.Single(logs.All, l => l.Level == LogLevel.Error);
        Assert.Null(Activity.Current);
    }
}
