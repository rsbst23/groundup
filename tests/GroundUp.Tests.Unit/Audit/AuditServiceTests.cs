using FluentAssertions;
using GroundUp.Audit;
using GroundUp.Audit.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Constants;
using GroundUp.Core.Models;
using GroundUp.Events;
using GroundUp.Events.Outbox;
using GroundUp.Tests.Unit.Events.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace GroundUp.Tests.Unit.Audit;

/// <summary><see cref="AuditService"/> and <c>AddGroundUpAudit</c> (GU-39).</summary>
public sealed class AuditServiceTests
{
    private readonly IAuditRepository _repository = Substitute.For<IAuditRepository>();
    private readonly IEventBus _bus = Substitute.For<IEventBus>();
    private readonly IScopeWideAuthorizer _authorizer = Substitute.For<IScopeWideAuthorizer>();
    private readonly Guid _tenant = Guid.NewGuid();

    private AuditService Create() => new(_repository, _bus, _authorizer);

    private static PaginatedData<AuditEntryDto> Empty() => new() { Items = [], PageNumber = 1, PageSize = 25, TotalRecords = 0 };

    [Fact]
    public async Task Log_PublishesAManualEntry_WithItsRecordAndDetails()
    {
        AuditEntryRequestedEvent? published = null;
        await _bus.PublishAsync(Arg.Do<AuditEntryRequestedEvent>(e => published = e), Arg.Any<CancellationToken>());

        await Create().LogAsync("project.key-changed", new AuditRecord("Project", "p1", "WEB"), "changed the project key from WS to WEB", new { old = "WS", @new = "WEB" });

        published.Should().NotBeNull();
        (published!.Action, published.RecordType, published.RecordId, published.RecordLabel).Should().Be(("project.key-changed", "Project", "p1", "WEB"));
        published.Details!.Value.GetProperty("new").GetString().Should().Be("WEB");
        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task List_ForAnOrganization_AsksForItsEntries_AndWithoutAccess_IsEmpty()
    {
        _repository.ListAsync(default!, default, default).ReturnsForAnyArgs(Empty());
        _authorizer.AccessAsync(AuditPermissionKeys.Read, Arg.Any<CancellationToken>()).Returns(ScopeWideAccess.Of(_tenant), ScopeWideAccess.Everything, ScopeWideAccess.None);

        await Create().ListAsync(new FilterParams());
        await Create().ListAsync(new FilterParams());
        var none = await Create().ListAsync(new FilterParams { PageSize = 10 });

        await _repository.Received(1).ListAsync(Arg.Any<FilterParams>(), _tenant, Arg.Any<GroundUp.Core.Security.RecordVisibilityQuery?>(), Arg.Any<CancellationToken>());
        await _repository.Received(1).ListAsync(Arg.Any<FilterParams>(), null, Arg.Any<GroundUp.Core.Security.RecordVisibilityQuery?>(), Arg.Any<CancellationToken>());
        none.Data!.Items.Should().BeEmpty();
        none.Data.PageSize.Should().Be(10);
        await _repository.ReceivedWithAnyArgs(2).ListAsync(default!, default, default);
    }

    [Fact]
    public async Task History_IsTheRecordsEntries_WithoutAnAccessCheck()
    {
        _repository.HistoryAsync("Issue", "i1", Arg.Any<FilterParams>(), Arg.Any<CancellationToken>()).Returns(Empty());

        var history = await Create().HistoryAsync("Issue", "i1", new FilterParams());

        history.Success.Should().BeTrue();
        await _authorizer.DidNotReceiveWithAnyArgs().AccessAsync(default!, default);
    }

    [Fact]
    public void AddGroundUpAudit_RegistersTheListenersByType_AndTheSweeperOnlyWithARetention()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddGroundUpEvents(events => events.UseOutbox());
        services.AddGroundUpAudit(audit => audit.Record<WidgetDto>());
        var withRetention = new ServiceCollection();
        withRetention.AddGroundUpAudit(audit => audit.Retain(TimeSpan.FromDays(365)));

        using var provider = services.BuildServiceProvider();
        var registry = provider.GetRequiredService<DurableListenerRegistry>();
        registry.ListenersOf(typeof(EntityUpdatedEvent<WidgetDto>)).Should().Equal(typeof(RecordAuditListener<WidgetDto>));
        registry.ListenersOf(typeof(AuditEntryRequestedEvent)).Should().Equal(typeof(ManualAuditListener));
        registry.RegisteredWithAFactory.Should().BeEmpty();
        services.Should().NotContain(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(AuditRetentionSweeper));
        withRetention.Should().Contain(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(AuditRetentionSweeper));
    }
}