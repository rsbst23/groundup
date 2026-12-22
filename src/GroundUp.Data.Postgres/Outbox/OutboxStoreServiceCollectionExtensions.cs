using GroundUp.Events.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Data.Postgres.Outbox;

/// <summary>Registers a database context's outbox (GU-125).</summary>
public static class OutboxStoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers <typeparamref name="TContext"/>'s outbox store (its tables come from <see cref="OutboxModel.Apply"/>), and
    /// its <see cref="DbContextUnitOfWork{TContext}"/>. Registered whether or not the app uses the outbox: the tables
    /// exist either way, empty when it is off.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="isDefault">Whether events published outside a transaction go here (the app's context).</param>
    public static IServiceCollection AddGroundUpOutboxStore<TContext>(this IServiceCollection services, bool isDefault)
        where TContext : DbContext
    {
        services.AddScoped(sp => new PostgresOutboxStore<TContext>(
            sp.GetRequiredService<TContext>(), sp.GetRequiredService<IServiceScopeFactory>(), isDefault));
        services.AddScoped<IOutboxStore>(sp => sp.GetRequiredService<PostgresOutboxStore<TContext>>());
        services.AddScoped<DbContextUnitOfWork<TContext>>();
        return services;
    }
}