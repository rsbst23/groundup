using GroundUp.Auth.Services.Scopes;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Events.Outbox;
using ProjectTracker.Api.Data;
using GroundUp.Tests.Common.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ProjectTracker.Tests.Integration.Fixtures;

/// <summary>
/// Concrete WebApplicationFactory for the Sample app. Extends the generic
/// GroundUpWebApplicationFactory with Program and ProjectTrackerDbContext.
/// Demonstrates the pattern consuming applications follow.
/// </summary>
public sealed class ProjectTrackerApiFactory : GroundUpWebApplicationFactory<Program, ProjectTrackerDbContext>, IAsyncLifetime
{
    /// <summary>
    /// Starts the container and migrates (the base), then runs the scope level seeder: at startup it ran
    /// before the migration created its table, and the project endpoints need the levels (GU-105).
    /// </summary>
    public new async Task InitializeAsync()
    {
        await base.InitializeAsync();
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetServices<IDataSeeder>().OfType<GroundUp.Services.Scopes.ScopeLevelSeeder>().Single().SeedAsync();
    }

    /// <summary>
    /// These tests cover the sample's CRUD and tenant isolation against the sample's own database
    /// only; project access (GU-105 scope lifecycle) needs the auth database and is covered by the
    /// framework's integration tests. So creating and deleting a project is always allowed here.
    /// </summary>
    protected override void ConfigureTestServices(IServiceCollection services)
    {
        // GU-125: no background worker in tests
        services.PostConfigure<OutboxOptions>(o => o.RunInBackground = false);
        services.RemoveAll<IScopeLifecycleService>();
        services.AddScoped<IScopeLifecycleService, AllowAllScopeLifecycle>();
    }

    /// <summary>
    /// A client signed in (bearer token) to an organization: a new one unless given. The sample's data
    /// is tenant-scoped (GU-92), so its endpoints need one; a new organization per client keeps tests
    /// from seeing each other's rows.
    /// </summary>
    public HttpClient CreateOrganizationClient(Guid? tenantId = null)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer", TestTokens.Create(tenantId ?? Guid.NewGuid()));
        return client;
    }

    /// <summary>A scope lifecycle that allows everything and stores nothing.</summary>
    private sealed class AllowAllScopeLifecycle : IScopeLifecycleService
    {
        public Task<OperationResult> CanCreateUnderAsync(ScopeRef parent, Guid creatorUserId, CancellationToken cancellationToken = default)
            => Task.FromResult(OperationResult.Ok());

        public Task<OperationResult> OnScopeCreatedAsync(ScopeRef scope, Guid creatorUserId, CancellationToken cancellationToken = default)
            => Task.FromResult(OperationResult.Ok());

        public Task<OperationResult> OnScopeDeletedAsync(ScopeRef scope, CancellationToken cancellationToken = default)
            => Task.FromResult(OperationResult.Ok());
    }
}