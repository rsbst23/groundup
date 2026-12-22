using System.Text.Json;
using FluentAssertions;
using GroundUp.Audit;
using GroundUp.Audit.Core;
using GroundUp.Events;
using GroundUp.Tests.Unit.Events.Outbox;
using NSubstitute;

namespace GroundUp.Tests.Unit.Audit;

/// <summary>
/// The audit module's listeners (GU-39): a record's three events and a manual or framework event each become one entry,
/// with who, where and when from the delivery context, else from the event.
/// </summary>
public sealed class AuditListenerTests
{
    private readonly IAuditRepository _repository = Substitute.For<IAuditRepository>();
    private readonly IEventDeliveryContext _delivery = new EventDeliveryContext();
    private readonly List<AuditEntryDto> _written = [];
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _user = Guid.NewGuid();

    public AuditListenerTests()
    {
        _repository.AddAsync(Arg.Do<AuditEntryDto>(_written.Add), Arg.Any<CancellationToken>()).Returns(true);
    }

    private IDisposable Delivering(IEvent @event)
        => EventDelivery.Begin(new EventDeliveryInfo(@event.EventId, _user, "Dana", _tenant, "corr-1", @event.OccurredAt));

    private static readonly WidgetDto Widget = new(Guid.NewGuid(), "Sprocket");

    [Fact]
    public async Task Created_IsOneEntry_WithTheRecord_AndTheDeliverysWho()
    {
        var listener = new RecordAuditListener<WidgetDto>(_repository, _delivery);
        var created = new EntityCreatedEvent<WidgetDto> { Entity = Widget, RecordLabel = "W-1" };

        using (Delivering(created))
            await listener.HandleAsync(created);

        var entry = _written.Should().ContainSingle().Subject;
        entry.EventId.Should().Be(created.EventId);
        entry.Action.Should().Be(AuditActions.Created);
        (entry.RecordType, entry.RecordId, entry.RecordLabel).Should().Be(("Widget", Widget.Id.ToString(), "W-1"));
        (entry.TenantId, entry.UserId, entry.UserName, entry.CorrelationId).Should().Be((_tenant, _user, "Dana", "corr-1"));
        entry.Values!.Value.GetProperty("name").GetString().Should().Be("Sprocket");
    }

    [Fact]
    public async Task Updated_HoldsTheChanges_AndDeleted_Nothing()
    {
        var listener = new RecordAuditListener<WidgetDto>(_repository, _delivery);
        var updated = new EntityUpdatedEvent<WidgetDto>
        {
            Entity = Widget with { Name = "Gear" },
            Changes = EntityChanges.Between(Widget, Widget with { Name = "Gear" }),
        };
        var deleted = new EntityDeletedEvent<WidgetDto> { EntityId = Widget.Id };

        using (Delivering(updated))
            await listener.HandleAsync(updated);
        using (Delivering(deleted))
            await listener.HandleAsync(deleted);

        _written.Select(e => e.Action).Should().Equal(AuditActions.Updated, AuditActions.Deleted);
        var change = _written[0].Values!.Value[0];
        (change.GetProperty("field").GetString(), change.GetProperty("oldValue").GetString(), change.GetProperty("newValue").GetString())
            .Should().Be(("name", "Sprocket", "Gear"));
        _written[1].Values.Should().BeNull();
        _written[1].RecordId.Should().Be(Widget.Id.ToString());
    }

    [Fact]
    public async Task OutsideADelivery_TheEventsOwnTenantUserAndTime_AreUsed()
    {
        var listener = new RecordAuditListener<WidgetDto>(_repository, _delivery);
        var created = new EntityCreatedEvent<WidgetDto> { Entity = Widget, TenantId = _tenant, UserId = _user };

        await listener.HandleAsync(created);

        var entry = _written.Single();
        (entry.TenantId, entry.UserId, entry.UserName, entry.OccurredAt).Should().Be((_tenant, _user, (string?)null, created.OccurredAt));
    }

    [Fact]
    public async Task AManualEntry_KeepsItsActionDescriptionAndDetails()
    {
        using var details = JsonDocument.Parse("""{"old":"WS","new":"WEB"}""");
        var requested = new AuditEntryRequestedEvent
        {
            Action = "project.key-changed",
            Description = "changed the project key from WS to WEB",
            RecordType = "Project",
            RecordId = "p1",
            RecordLabel = "WEB",
            Details = details.RootElement.Clone(),
        };

        using (Delivering(requested))
            await new ManualAuditListener(_repository, _delivery).HandleAsync(requested);

        var entry = _written.Single();
        (entry.Action, entry.Description, entry.RecordType, entry.RecordLabel).Should()
            .Be(("project.key-changed", "changed the project key from WS to WEB", "Project", "WEB"));
        entry.Values!.Value.GetProperty("new").GetString().Should().Be("WEB");
    }

    [Fact]
    public async Task AFrameworkEvent_IsWrittenAsItsDescriptionSays_OrNotAtAll()
    {
        var descriptions = new AuditDescriptions();
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        services.AddGroundUpAudit(a => a.Event<WidgetShipped>(e => e.Carrier == "skip"
            ? null
            : new AuditDescription("widget.shipped", new AuditRecord("Widget", "w1", null), $"shipped with {e.Carrier}", new { e.Carrier })));
        var registered = (AuditDescriptions)services.Single(d => d.ServiceType == typeof(AuditDescriptions)).ImplementationInstance!;
        var listener = new EventAuditListener<WidgetShipped>(_repository, _delivery, registered);

        await listener.HandleAsync(new WidgetShipped { Carrier = "Post" });
        await listener.HandleAsync(new WidgetShipped { Carrier = "skip" });

        var entry = _written.Should().ContainSingle().Subject;
        (entry.Action, entry.Description).Should().Be(("widget.shipped", "shipped with Post"));
        entry.Values!.Value.GetProperty("carrier").GetString().Should().Be("Post");
        descriptions.Describe(new WidgetShipped { Carrier = "x" }).Should().BeNull("an unregistered type is not described");
    }
}