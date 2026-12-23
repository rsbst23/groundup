using GroundUp.Core.Abstractions;
using GroundUp.Data.Postgres;
using GroundUp.Security.Repositories;
using GroundUp.Security.Core;
using GroundUp.Security.Core.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GroundUp.Security.Data.Postgres;

/// <summary>Registers object-level security's data side for a context (GU-40).</summary>
public static class SecurityPostgresServiceCollectionExtensions
{
    /// <summary>
    /// Recomputes effective grants on <typeparamref name="TContext"/>'s saves and through <see cref="IAccessRecompute"/>.
    /// The context applies <see cref="SecurityModel"/> in <c>OnModelCreating</c> and is registered with
    /// <c>AddGroundUpPostgres&lt;TContext&gt;</c>, which adds the interceptor. Call after <c>AddGroundUpSecurity</c>.
    /// </summary>
    public static IServiceCollection AddGroundUpSecurityPostgres<TContext>(this IServiceCollection services)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(sp => new AccessChangeInterceptor(sp.GetRequiredService<SecurityOptions>()));
        services.AddSingleton(sp => new ContextInterceptor<TContext>(sp.GetRequiredService<AccessChangeInterceptor>()));
        services.TryAddScoped<IAccessRecompute>(sp =>
            new PostgresAccessRecompute(sp.GetRequiredService<TContext>(), sp.GetRequiredService<SecurityOptions>()));
        services.TryAddScoped<IAccessGrantRepository>(sp => new AccessGrantRepository(
            sp.GetRequiredService<TContext>(),
            sp.GetRequiredService<ITenantContext>(),
            sp.GetRequiredService<SecurityOptions>(),
            sp.GetService<TimeProvider>() ?? TimeProvider.System,
            sp.GetRequiredService<ICurrentUser>()));
        services.TryAddScoped<IAccessGrantUnitOfWork, SecurityUnitOfWork<TContext>>();
        return services;
    }
}
