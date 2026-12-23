using FluentAssertions;
using GroundUp.Audit;
using GroundUp.Audit.Core;
using GroundUp.Audit.Data.Postgres;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using GroundUp.Core.Security;
using GroundUp.Data.Abstractions;
using GroundUp.Data.Postgres;
using GroundUp.Data.Postgres.Outbox;
using GroundUp.Events;
using GroundUp.Events.Outbox;
using GroundUp.Security;
using GroundUp.Security.Core;
using GroundUp.Security.Core.Entities;
using GroundUp.Security.Data.Postgres;
using GroundUp.Security.Repositories;
using GroundUp.Services.Events;
using GroundUp.Tests.Host.Data;
using GroundUp.Tests.Host.Documents;
using GroundUp.Tests.Integration.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace GroundUp.Tests.Integration.Security;

/// <summary>
/// The Events page and the Audit log follow the grants (GU-40, gap Q1), on Postgres through the outbox: a document in
/// folder A (the reader's role has Reader there) and one in folder B (no grant). Their events are tagged when published,
/// the audit entries keep the tag, and a reader with <c>events.read</c> and <c>audit.read</c> sees only A's. A document
/// deleted in the request is tagged from where it sat. Access resolution is a stand-in; the HTTP tests use the auth module.
/// </summary>
[Collection("Postgres")]
public sealed class HiddenEntriesTests
{
    private static readonly ScopeLevelDto TeamLevel = new(Guid.NewGuid(), "team", "Team", null, null, true, true, 2);
    private readonly PostgresFixture _fixture;
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _user = Guid.NewGuid();
    private readonly Guid _team = Guid.NewGuid();
    private readonly Guid _role = Guid.NewGuid();
    private readonly Guid _reader = Guid.NewGuid();
    private readonly IScopeWideAuthorizer _authorizer = Substitute.For<IScopeWideAuthorizer>();

    public HiddenEntriesTests(PostgresFixture fixture)
    {
        _fixture = fixture;
        _authorizer.AccessAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(ScopeWideAccess.Everything);
    }

    [Fact]
    public async Task EventsAndAuditEntries_OfADocumentTheReaderMayNotRead_AreLeftOut_AndItsEventIsNotFound()
    {
        await using var provider = await BuildAsync();
        var (inA, inB) = await SeedAsync(provider);
        await PublishAsync(provider, new EntityCreatedEvent<DocumentDto> { Entity = inA });
        await PublishAsync(provider, new EntityCreatedEvent<DocumentDto> { Entity = inB });
        await DrainAsync(provider);

        await using var scope = provider.CreateAsyncScope();
        var events = scope.ServiceProvider.GetRequiredService<IEventsService>();
        var listed = (await events.ListAsync(new FilterParams { PageSize = 50 })).Data!.Items.Where(e => e.RecordType == nameof(Document)).ToList();
        listed.Select(e => e.RecordId).Should().Equal(inA.Id.ToString());
        listed[0].AccessScopeId.Should().Be(_team);

        var hiddenEvent = await HiddenEventIdAsync(provider, inB.Id);
        (await events.GetAsync(hiddenEvent)).StatusCode.Should().Be(404);

        var entries = (await scope.ServiceProvider.GetRequiredService<IAuditService>().ListAsync(new FilterParams { PageSize = 50 })).Data!.Items;
        entries.Where(e => e.RecordType == nameof(Document)).Select(e => e.RecordId).Should().Equal(inA.Id.ToString());
    }

    [Fact]
    public async Task ADocumentDeletedInTheRequest_ItsEventIsTaggedFromWhereItSat()
    {
        await using var provider = await BuildAsync();
        var (_, inB) = await SeedAsync(provider);

        await using (var scope = provider.CreateAsyncScope())
        {
            var documents = scope.ServiceProvider.GetRequiredService<DocumentRepository>();
            using (scope.ServiceProvider.GetRequiredService<IRecordAccessScope>().AsSystem("Test: delete a restricted document"))
            {
                (await documents.DeleteAsync(inB.Id)).Success.Should().BeTrue();
            }

            await scope.ServiceProvider.GetRequiredService<IEventBus>().PublishAsync(new EntityDeletedEvent<DocumentDto> { EntityId = inB.Id });
        }

        var tag = await TagOfStoredEventAsync(provider, inB.Id);
        tag.Should().Be((_team, (Guid?)inB.FolderId));
    }

    // ---- The host ----

    private async Task<ServiceProvider> BuildAsync()
    {
        var connectionString = new Npgsql.NpgsqlConnectionStringBuilder(_fixture.ConnectionString) { Database = $"hidden_{Guid.NewGuid():N}" }.ConnectionString;
        await using (var app = new HostDbContext(new DbContextOptionsBuilder<HostDbContext>().UseNpgsql(connectionString).Options))
            await app.Database.MigrateAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<HostDbContext>(options => options.UseNpgsql(connectionString));
        services.AddSingleton<IUniqueConstraintDetector, PostgresUniqueConstraintDetector>();
        services.AddGroundUpOutboxStore<HostDbContext>(isDefault: true);
        services.AddGroundUpEvents(events => events.UseOutbox(o => o.RunInBackground = false));
        services.AddSingleton(Substitute.For<IHostApplicationLifetime>());
        var user = Substitute.For<ICurrentUser>();
        user.UserId.Returns(_user);
        services.AddSingleton(user);
        services.AddScoped<TenantContext>(_ => new TenantContext { TenantId = _tenant });
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddSingleton(_authorizer);
        services.AddScoped<IEventsService, EventsService>();
        services.AddGroundUpAudit(audit => audit.Record<DocumentDto>());
        services.AddGroundUpAuditPostgres(connectionString);

        // The reader holds the feature at the team with one role, whose Reader policy allows read
        var resolver = Substitute.For<IRecordAccessResolver>();
        resolver.ResolveAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<ScopeRef>>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(call => new RecordAccess(
                call.Arg<IReadOnlyCollection<ScopeRef>>().Select(s => new ScopeAccess(s, true, [AccessPairKey.Of(s.ScopeId, _role)])).ToList(),
                [_reader],
                []));
        services.AddScoped(_ => resolver);
        var levels = Substitute.For<IScopeLevelRegistry>();
        levels.GetAsync("team", Arg.Any<CancellationToken>()).Returns(TeamLevel);
        services.AddSingleton(levels);
        services.AddGroundUpSecurity(security => security
            .Container<Folder>(c => c.Parent(f => f.ParentId).Scope(f => f.TeamId, "team").Named(() => "folder", () => "folders"))
            .Secure<Document>(s => s.Scope(d => d.TeamId, "team").AccessKey(d => d.FolderId).InContainer<Folder>()
                .Permissions("docs.read", "docs.create", "docs.update", "docs.delete")));
        services.AddGroundUpSecurityPostgres<HostDbContext>();
        services.AddScoped<DbContext>(sp => sp.GetRequiredService<HostDbContext>());
        services.AddScoped(sp => new DocumentRepository(sp.GetRequiredService<HostDbContext>(), sp.GetRequiredService<ITenantContext>(), sp.GetRequiredService<RecordSecurity>()));

        var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        foreach (var migrator in scope.ServiceProvider.GetServices<IDatabaseMigrator>())
            await migrator.MigrateAsync();
        return provider;
    }

    private async Task<(DocumentDto InA, DocumentDto InB)> SeedAsync(ServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HostDbContext>();
        var a = new Folder { TenantId = _tenant, TeamId = _team, Name = "A" };
        var b = new Folder { TenantId = _tenant, TeamId = _team, Name = "B" };
        db.Folders.AddRange(a, b);
        await db.SaveChangesAsync();
        var inA = new Document { TenantId = _tenant, TeamId = _team, FolderId = a.Id, Title = "In A" };
        var inB = new Document { TenantId = _tenant, TeamId = _team, FolderId = b.Id, Title = "In B" };
        db.Documents.AddRange(inA, inB);
        db.Set<AccessGrant>().Add(new AccessGrant { TenantId = _tenant, ScopeId = _team, ItemType = nameof(Folder), ItemId = a.Id, RoleId = _role, PolicyId = _reader });
        await db.SaveChangesAsync();
        await scope.ServiceProvider.GetRequiredService<IAccessRecompute>().RecomputeAsync(_team, nameof(Folder), [a.Id]);
        return (DocumentMapper.ToDto(inA), DocumentMapper.ToDto(inB));
    }

    private static async Task PublishAsync<TEvent>(ServiceProvider provider, TEvent @event)
        where TEvent : IEvent
    {
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IEventBus>().PublishAsync(@event);
    }

    private static async Task DrainAsync(ServiceProvider provider)
    {
        var dispatcher = provider.GetRequiredService<IOutboxDispatcher>();
        while ((await dispatcher.DeliverDueAsync()).Taken > 0)
        {
        }
    }

    private static async Task<Guid> HiddenEventIdAsync(ServiceProvider provider, Guid documentId)
    {
        await using var scope = provider.CreateAsyncScope();
        var id = documentId.ToString();
        return await scope.ServiceProvider.GetRequiredService<HostDbContext>().Set<OutboxEvent>()
            .Where(e => e.RecordId == id).Select(e => e.Id).SingleAsync();
    }

    private static async Task<(Guid?, Guid?)> TagOfStoredEventAsync(ServiceProvider provider, Guid documentId)
    {
        await using var scope = provider.CreateAsyncScope();
        var id = documentId.ToString();
        var stored = await scope.ServiceProvider.GetRequiredService<HostDbContext>().Set<OutboxEvent>()
            .Where(e => e.RecordId == id).Select(e => new { e.AccessScopeId, e.AccessKey }).SingleAsync();
        return (stored.AccessScopeId, stored.AccessKey);
    }
}
