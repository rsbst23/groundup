using GroundUp.Core.Abstractions;
using GroundUp.Data.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GroundUp.Services.Scopes;

/// <summary>
/// Extension methods for registering scope levels.
/// </summary>
public static class ScopesServiceCollectionExtensions
{
    /// <summary>
    /// Registers the scope levels (System, Tenant unless left out, and the application's own), the
    /// startup validation of those registrations, <see cref="IScopeLevelRegistry"/> and the
    /// <see cref="ScopeLevelSeeder"/> that syncs them to the level table. Safe to call more than once:
    /// the services are added once and every <paramref name="configure"/> is applied.
    /// The level table itself is registered by the data project (<c>AddGroundUpPostgres</c>).
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Adds application levels or leaves out the Tenant level.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddGroundUpScopes(
        this IServiceCollection services,
        Action<ScopeLevelBuilder>? configure = null)
    {
        if (!services.Any(d => d.ServiceType == typeof(IScopeLevelRegistry)))
        {
            services.AddOptions<ScopeLevelOptions>().ValidateOnStart();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ScopeLevelOptions>, ScopeLevelOptionsValidator>());
            services.AddSingleton<IScopeLevelRegistry, ScopeLevelRegistry>();
            services.AddScoped<IDataSeeder, ScopeLevelSeeder>();
        }

        if (configure is not null)
        {
            services.Configure<ScopeLevelOptions>(options => configure(new ScopeLevelBuilder(options)));
        }

        return services;
    }
}
