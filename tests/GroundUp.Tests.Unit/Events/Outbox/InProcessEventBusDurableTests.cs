using FluentAssertions;
using GroundUp.Events;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace GroundUp.Tests.Unit.Events.Outbox;

/// <summary>GU-125, R1.4: without the outbox, durable listeners run in the request after the immediate ones.</summary>
public sealed class InProcessEventBusDurableTests
{
    [Fact]
    public async Task Publish_WithoutTheOutbox_RunsDurableListenersAfterTheImmediateOnes()
    {
        var order = new List<string>();
        var immediate = Substitute.For<IEventHandler<EntityCreatedEvent<WidgetDto>>>();
        immediate.HandleAsync(default!, default).ReturnsForAnyArgs(_ => { order.Add("immediate"); return Task.CompletedTask; });
        var durable = new RecordingDurableListener { Before = _ => { order.Add("durable"); return Task.CompletedTask; } };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddGroundUpEvents();
        services.AddSingleton<IDurableEventHandler<EntityCreatedEvent<WidgetDto>>>(durable);
        services.AddSingleton(immediate);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        await scope.ServiceProvider.GetRequiredService<IEventBus>().PublishAsync(new EntityCreatedEvent<WidgetDto> { Entity = new WidgetDto(Guid.NewGuid(), "A") });

        order.Should().Equal("immediate", "durable");
        durable.Seen.Should().NotBeNull("GU-39: a listener in the request has the delivery context too");
        durable.Received.Should().ContainSingle();
    }

    [Fact]
    public async Task Publish_AFailingDurableListener_DoesNotFailThePublish()
    {
        var durable = new RecordingDurableListener { Throw = new InvalidOperationException("boom") };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddGroundUpEvents();
        services.AddSingleton<IDurableEventHandler<EntityCreatedEvent<WidgetDto>>>(durable);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var publish = () => scope.ServiceProvider.GetRequiredService<IEventBus>().PublishAsync(new EntityCreatedEvent<WidgetDto> { Entity = new WidgetDto(Guid.NewGuid(), "A") });

        await publish.Should().NotThrowAsync();
    }
}