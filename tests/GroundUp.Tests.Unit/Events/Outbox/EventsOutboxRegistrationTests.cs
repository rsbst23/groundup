using FluentAssertions;
using GroundUp.Events;
using GroundUp.Events.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GroundUp.Tests.Unit.Events.Outbox;

/// <summary>GU-125, R1: the delivery is chosen when the events module is registered.</summary>
public sealed class EventsOutboxRegistrationTests
{
    [Fact]
    public void AddGroundUpEvents_ByDefault_IsTheInProcessBus_WithNoWorker()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddGroundUpEvents();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IEventBus>().Should().BeOfType<InProcessEventBus>();
        provider.GetServices<IHostedService>().Should().BeEmpty();
        provider.GetService<IOutboxDispatcher>().Should().BeNull();
    }

    [Fact]
    public void AddGroundUpEvents_WithTheOutbox_IsTheOutboxBus_AndOneWorker_WithItsOptions()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(NSubstitute.Substitute.For<IHostApplicationLifetime>());
        services.AddGroundUpEvents(events => events.UseOutbox(o => o.MaxAttempts = 4));
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IEventBus>().Should().BeOfType<OutboxEventBus>();
        provider.GetServices<IHostedService>().Should().ContainSingle().Which.Should().BeSameAs(provider.GetRequiredService<IOutboxDispatcher>());
        provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<OutboxOptions>>().Value.MaxAttempts.Should().Be(4);
    }

    [Fact]
    public void Registry_ReadsListenersRegisteredAfterTheEventsModule_AndNamesFactoryOnesApart()
    {
        var services = new ServiceCollection();
        services.AddGroundUpEvents(events => events.UseOutbox());
        services.AddScoped<IDurableEventHandler<EntityCreatedEvent<WidgetDto>>, RecordingDurableListener>();
        services.AddScoped<IDurableEventHandler<EntityCreatedEvent<WidgetDto>>>(_ => new OtherDurableListener());
        using var provider = services.BuildServiceProvider();
        var registry = provider.GetRequiredService<DurableListenerRegistry>();

        registry.ListenersOf(typeof(EntityCreatedEvent<WidgetDto>)).Should().Equal(typeof(RecordingDurableListener));
        registry.RegisteredWithAFactory.Should().ContainSingle();
        registry.TryGetEventType(EventTypeNames.Of(typeof(EntityCreatedEvent<WidgetDto>)), out var type).Should().BeTrue();
        type.Should().Be(typeof(EntityCreatedEvent<WidgetDto>));
        registry.TryGetEventType("System.Diagnostics.Process", out _).Should().BeFalse();
    }
}