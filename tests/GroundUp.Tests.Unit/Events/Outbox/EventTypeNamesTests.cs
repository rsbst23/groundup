using FluentAssertions;
using GroundUp.Events;

namespace GroundUp.Tests.Unit.Events.Outbox;

/// <summary><see cref="EventTypeNames"/> (GU-125): stable names without assemblies or versions.</summary>
public sealed class EventTypeNamesTests
{
    [Fact]
    public void Of_AGenericEvent_NamesItsArgumentsTheSameWay()
    {
        EventTypeNames.Of(typeof(EntityUpdatedEvent<WidgetDto>))
            .Should().Be("GroundUp.Events.EntityUpdatedEvent<GroundUp.Tests.Unit.Events.Outbox.WidgetDto>");
    }

    [Fact]
    public void Of_APlainType_IsItsFullName()
    {
        EventTypeNames.Of(typeof(WidgetShipped)).Should().Be("GroundUp.Tests.Unit.Events.Outbox.WidgetShipped");
    }

    [Fact]
    public void Of_ANestedType_KeepsItsDeclaringType()
    {
        EventTypeNames.Of(typeof(Nested)).Should().Be("GroundUp.Tests.Unit.Events.Outbox.EventTypeNamesTests+Nested");
    }

    [Fact]
    public void Of_NeverHoldsAnAssemblyOrVersion()
    {
        EventTypeNames.Of(typeof(EntityCreatedEvent<Dictionary<string, List<int>>>))
            .Should().Be("GroundUp.Events.EntityCreatedEvent<System.Collections.Generic.Dictionary<System.String,System.Collections.Generic.List<System.Int32>>>");
    }

    private sealed class Nested;
}