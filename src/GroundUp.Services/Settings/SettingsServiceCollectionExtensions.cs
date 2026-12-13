using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using GroundUp.Services.Scopes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GroundUp.Services.Settings;

/// <summary>
/// Extension methods for registering the GroundUp settings module
/// in the dependency injection container.
/// </summary>
public static class SettingsServiceCollectionExtensions
{
    /// <summary>
    /// Registers all settings module services: <see cref="ISettingsService"/>,
    /// <see cref="IScopeChainProvider"/>, <see cref="ISettingsAdminService"/>,
    /// in-memory cache, cache invalidation handler, and <see cref="SettingsCacheKeyTracker"/>.
    /// <para>
    /// The <see cref="IScopeChainProvider"/> is registered with <c>TryAddScoped</c>,
    /// allowing consuming applications to override it by registering their own
    /// implementation before or after calling this method.
    /// </para>
    /// </summary>
    /// <param name="services">The service collection to register into.</param>
    /// <param name="configureCacheOptions">
    /// Optional action to configure <see cref="SettingsCacheOptions"/> (e.g., cache TTL).
    /// </param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddGroundUpSettings(
        this IServiceCollection services,
        Action<SettingsCacheOptions>? configureCacheOptions = null)
    {
        // The levels (System, Tenant and the application's own), synced at startup. A no-op when the
        // application has already called AddGroundUpScopes.
        services.AddGroundUpScopes();

        // Phase 6B: resolution service
        services.AddScoped<ISettingsService, SettingsService>();

        // Phase 6C: scope chain provider (overridable via TryAddScoped)
        services.TryAddScoped<IScopeChainProvider, DefaultScopeChainProvider>();

        // Settings authorization: allow-all default, replaced by the auth module when it is registered
        services.TryAddScoped<ISettingsAuthorizer, AllowAllSettingsAuthorizer>();

        // GU-91: a setting over the scope tree; the member-children browser is replaced by the auth module
        services.AddScoped<ISettingsTreeService, SettingsTreeService>();
        services.TryAddScoped<ISettingsScopeBrowser, NoMemberChildrenBrowser>();

        // Phase 6C: admin service
        services.AddScoped<ISettingsAdminService, SettingsAdminService>();

        // Phase 6C: caching
        services.AddMemoryCache();
        services.Configure<SettingsCacheOptions>(options =>
        {
            configureCacheOptions?.Invoke(options);
        });

        // Phase 6C: cache key tracker (singleton — shared between SettingsService and handler)
        services.TryAddSingleton<SettingsCacheKeyTracker>();

        // Phase 6C: cache invalidation event handler
        services.AddScoped<IEventHandler<SettingChangedEvent>, SettingsCacheInvalidationHandler>();

        return services;
    }
}
