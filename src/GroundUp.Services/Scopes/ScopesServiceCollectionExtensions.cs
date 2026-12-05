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
    /// startup validation of those registrations, <see cref="IScopeLevelRegistry"/>, the
    /// <see cref="ScopeLevelSeeder"/> that syncs them to the level table, the System hierarchy and a
    /// stand-in Tenant hierarchy, <see cref="IScopeChainService"/> and a default
    /// <see cref="ICurrentScope"/> (both replaceable). Safe to call more than once:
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

            // Hierarchies: System always; Tenant as a stand-in until the auth module registers its own
            services.AddScopeHierarchy<SystemScopeHierarchy>();
            services.AddScopeHierarchy<FlatTenantHierarchy>();
            services.AddHostedService<ScopeHierarchyStartupCheck>();

            services.AddMemoryCache();
            services.TryAddScoped<IScopeChainService, ScopeChainService>();
            services.TryAddScoped<ICurrentScope, DefaultCurrentScope>();
        }

        if (configure is not null)
        {
            services.Configure<ScopeLevelOptions>(options => configure(new ScopeLevelBuilder(options)));
        }

        return services;
    }

    /// <summary>
    /// Registers the hierarchy of one level (scoped). Register one for each level the application adds
    /// with <see cref="ScopeLevelBuilder.AddLevel"/>; the application does not start while a registered
    /// level has none. For a level served twice, the last registration wins.
    /// </summary>
    /// <typeparam name="THierarchy">The hierarchy.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddScopeHierarchy<THierarchy>(this IServiceCollection services)
        where THierarchy : class, IScopeHierarchy
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScopeHierarchy, THierarchy>());
        return services;
    }
}
