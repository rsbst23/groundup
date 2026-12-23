using System.Text.Json;
using FluentAssertions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Constants;
using GroundUp.Core.Models;
using GroundUp.Events.Outbox;
using GroundUp.Services.Events;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace GroundUp.Tests.Unit.Services;

/// <summary>
/// <see cref="EventsService"/> (GU-125): a page merged across outboxes, what the authorizer allows, and the refusals of
/// retry and dismiss.
/// </summary>
public sealed class EventsServiceTests
{
    private static readonly DateTime T0 = new(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
    private readonly IOutboxStore _app = Substitute.For<IOutboxStore>();
    private readonly IOutboxStore _auth = Substitute.For<IOutboxStore>();
    private readonly IScopeWideAuthorizer _authorizer = Substitute.For<IScopeWideAuthorizer>();
    private readonly Guid _tenant = Guid.NewGuid();

    public EventsServiceTests()
    {
        _authorizer.AccessAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(ScopeWideAccess.Everything);
    }

    private EventsService Create(OutboxSignal? signal = null)
    {
        var services = new ServiceCollection();
        if (signal is not null)
            services.AddSingleton(signal);
        return new EventsService([_app, _auth], _authorizer, services.BuildServiceProvider());
    }

    private OutboxEventDto Event(string module, int minutes, Guid? tenant = null, OutboxEventStatus status = OutboxEventStatus.Delivered)
        => new(Guid.NewGuid(), module, "Some.Event", tenant ?? _tenant, null, null, T0.AddMinutes(minutes), null, null, $"{module}-{minutes}", status, null, 1, 1);

    private static void Holds(IOutboxStore store, params OutboxEventDto[] rows)
        => store.ListAsync(default!, default, default, default).ReturnsForAnyArgs((rows, rows.Length));

    private void Detail(IOutboxStore store, OutboxEventDto @event, params OutboxDeliveryDto[] deliveries)
        => store.GetAsync(@event.Id, Arg.Any<CancellationToken>()).Returns(new OutboxEventDetailDto(@event, JsonDocument.Parse("{}").RootElement, deliveries));

    private static OutboxDeliveryDto Delivery(OutboxDeliveryStatus status = OutboxDeliveryStatus.Failed)
        => new(Guid.NewGuid(), "Some.Listener", status, 3, T0, "boom", null);

    [Fact]
    public async Task List_MergesTheOutboxes_NewestFirst_AndCutsThePage_WithTheWholeTotal()
    {
        Holds(_app, Event("App", 5), Event("App", 3), Event("App", 1));
        Holds(_auth, Event("Auth", 4), Event("Auth", 2));

        var second = await Create().ListAsync(new FilterParams { PageNumber = 2, PageSize = 2 });

        second.Data!.Items.Select(e => e.RecordLabel).Should().Equal("App-3", "Auth-2");
        second.Data.TotalRecords.Should().Be(5);
        await _app.Received(1).ListAsync(Arg.Any<FilterParams>(), null, 4, Arg.Any<GroundUp.Core.Security.RecordVisibilityQuery?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task List_SortedByAField_KeepsThatOrderAcrossOutboxes()
    {
        Holds(_app, Event("App", 1, status: OutboxEventStatus.Failed), Event("App", 2));
        Holds(_auth, Event("Auth", 3, status: OutboxEventStatus.Waiting));

        var page = await Create().ListAsync(new FilterParams { SortBy = "status desc", PageSize = 10 });

        page.Data!.Items.Select(e => e.Status).Should().Equal(OutboxEventStatus.Failed, OutboxEventStatus.Delivered, OutboxEventStatus.Waiting);
    }

    [Fact]
    public async Task List_ForAnOrganization_AsksEachOutboxForItsEventsOnly()
    {
        _authorizer.AccessAsync(EventsPermissionKeys.Read, Arg.Any<CancellationToken>()).Returns(ScopeWideAccess.Of(_tenant));
        Holds(_app);
        Holds(_auth);

        await Create().ListAsync(new FilterParams());

        await _app.Received(1).ListAsync(Arg.Any<FilterParams>(), _tenant, Arg.Any<int>(), Arg.Any<GroundUp.Core.Security.RecordVisibilityQuery?>(), Arg.Any<CancellationToken>());
        await _auth.Received(1).ListAsync(Arg.Any<FilterParams>(), _tenant, Arg.Any<int>(), Arg.Any<GroundUp.Core.Security.RecordVisibilityQuery?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task List_WithoutReadAccess_IsEmpty_AndReadsNoOutbox()
    {
        _authorizer.AccessAsync(EventsPermissionKeys.Read, Arg.Any<CancellationToken>()).Returns(ScopeWideAccess.None);

        var page = await Create().ListAsync(new FilterParams());

        page.Success.Should().BeTrue();
        page.Data!.Items.Should().BeEmpty();
        await _app.DidNotReceiveWithAnyArgs().ListAsync(default!, default, default, default);
    }

    [Fact]
    public async Task Get_AnotherOrganizationsEvent_IsNotFound()
    {
        _authorizer.AccessAsync(EventsPermissionKeys.Read, Arg.Any<CancellationToken>()).Returns(ScopeWideAccess.Of(_tenant));
        var other = Event("App", 1, tenant: Guid.NewGuid());
        Detail(_app, other);
        var system = Event("App", 2) with { TenantId = null };
        Detail(_app, system);

        (await Create().GetAsync(other.Id)).StatusCode.Should().Be(404);
        (await Create().GetAsync(system.Id)).StatusCode.Should().Be(404, "system events are for system-wide readers");
    }

    [Fact]
    public async Task Retry_AFailedDelivery_ChangesIt_AndWakesTheWorker()
    {
        var @event = Event("Auth", 1, status: OutboxEventStatus.Failed);
        var delivery = Delivery();
        _app.GetAsync(@event.Id, Arg.Any<CancellationToken>()).Returns((OutboxEventDetailDto?)null);
        Detail(_auth, @event, delivery);
        _auth.RetryAsync(@event.Id, delivery.Id, Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(true);
        var signal = new OutboxSignal();

        var result = await Create(signal).RetryAsync(@event.Id, delivery.Id);

        result.Success.Should().BeTrue();
        (await signal.WaitAsync(TimeSpan.Zero, CancellationToken.None)).Should().BeTrue();
    }

    [Fact]
    public async Task Retry_WithoutTheRetryKey_IsForbidden_AndChangesNothing()
    {
        _authorizer.AccessAsync(EventsPermissionKeys.Retry, Arg.Any<CancellationToken>()).Returns(ScopeWideAccess.None);
        var @event = Event("App", 1);
        var delivery = Delivery();
        Detail(_app, @event, delivery);

        var result = await Create().RetryAsync(@event.Id, delivery.Id);

        result.StatusCode.Should().Be(403);
        await _app.DidNotReceiveWithAnyArgs().RetryAsync(default, default, default, default);
    }

    [Fact]
    public async Task Dismiss_ADeliveryThatIsNotFailed_IsAConflict_AndAnUnknownOne_NotFound()
    {
        var @event = Event("App", 1);
        var delivered = Delivery(OutboxDeliveryStatus.Delivered);
        Detail(_app, @event, delivered);
        _app.DismissAsync(@event.Id, delivered.Id, Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(false);

        (await Create().DismissAsync(@event.Id, delivered.Id)).StatusCode.Should().Be(409);
        (await Create().DismissAsync(@event.Id, Guid.NewGuid())).StatusCode.Should().Be(404);
    }
}