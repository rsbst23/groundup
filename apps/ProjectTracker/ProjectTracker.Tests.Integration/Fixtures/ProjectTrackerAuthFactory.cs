using GroundUp.Auth.Data.Postgres.Seeders;
using GroundUp.Auth.Tests.Common.Fixtures;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using GroundUp.Events.Outbox;
using Microsoft.Extensions.DependencyInjection;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Dtos;
using Serilog.Core;
using Xunit;

namespace ProjectTracker.Tests.Integration.Fixtures;

/// <summary>
/// Project Tracker with GroundUp's auth module on one Postgres (GU-115): real permissions and scopes,
/// the identity provider mocked. On GroundUp's shared auth-enabled factory. After the base has started
/// it also seeds the permission catalogue and the roles Project Tracker defines in code (GU-113), which
/// startup would have done before the migrations existed.
/// </summary>
public sealed class ProjectTrackerAuthFactory : GroundUpAuthWebApplicationFactory<Program, ProjectTrackerDbContext>, IAsyncLifetime
{
    /// <summary>Starts the container and the host (the base), then seeds the permissions and the built-in roles.</summary>
    public new async Task InitializeAsync()
    {
        await base.InitializeAsync();
        using var scope = Services.CreateScope();
        var seeders = scope.ServiceProvider.GetServices<IDataSeeder>().ToList();
        await seeders.OfType<DefaultPermissionSeeder>().Single().SeedAsync();
        await seeders.OfType<BuiltInRoleSeeder>().Single().SeedAsync();
    }

    /// <summary>The issue events the host publishes (GU-92).</summary>
    public IssueEventRecorder IssueEvents { get; } = new();

    /// <inheritdoc />
    protected override void ConfigureTestServices(IServiceCollection services)
    {
        // GU-125: no background worker; a test that needs deliveries runs a round itself (IOutboxDispatcher)
        services.PostConfigure<OutboxOptions>(o => o.RunInBackground = false);
        services.AddSingleton(IssueEvents);
        services.AddScoped<IssueEventRecorder.Handler>();
        services.AddScoped<IEventHandler<EntityCreatedEvent<IssueDto>>>(sp => sp.GetRequiredService<IssueEventRecorder.Handler>());
        services.AddScoped<IEventHandler<EntityUpdatedEvent<IssueDto>>>(sp => sp.GetRequiredService<IssueEventRecorder.Handler>());
        services.AddScoped<IEventHandler<EntityDeletedEvent<IssueDto>>>(sp => sp.GetRequiredService<IssueEventRecorder.Handler>());

        // GU-123: what Serilog writes (it reads the sinks registered in services)
        services.AddSingleton<ILogEventSink>(LogEvents);
    }

    /// <summary>Every Serilog event the host writes (GU-123). Look events up by correlation ID: test classes share the host.</summary>
    public CapturingLogEventSink LogEvents { get; } = new();
}
