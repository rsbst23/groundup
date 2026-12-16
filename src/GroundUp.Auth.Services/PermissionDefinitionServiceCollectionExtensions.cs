using GroundUp.Auth.Core.Permissions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GroundUp.Auth.Services;

/// <summary>
/// How an application declares its own permissions (GU-118). The framework's keys use the same
/// registration, so an application's keys are seeded, validated at startup, listed in the catalogue and
/// checked by the convention tests exactly like GroundUp's.
/// </summary>
public static class PermissionDefinitionServiceCollectionExtensions
{
    /// <summary>
    /// Registers a provider of permission definitions. Adding the same provider twice registers it once.
    /// Registers the <see cref="PermissionCatalog"/> that merges every provider, if it is not registered yet.
    /// </summary>
    /// <typeparam name="TProvider">The provider; it needs a public parameterless constructor so tests can create it.</typeparam>
    /// <param name="services">The service collection.</param>
    public static IServiceCollection AddPermissionDefinitions<TProvider>(this IServiceCollection services)
        where TProvider : class, IPermissionDefinitionProvider, new()
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IPermissionDefinitionProvider, TProvider>());
        services.TryAddSingleton(sp => new PermissionCatalog(sp.GetServices<IPermissionDefinitionProvider>()));
        return services;
    }
}
