using GroundUp.Auth.Core.Roles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GroundUp.Auth.Services;

/// <summary>
/// How an application declares roles it defines in code (GU-113). They are seeded at startup, owned at
/// System, so every organization and scope below sees them read-only.
/// </summary>
public static class BuiltInRoleServiceCollectionExtensions
{
    /// <summary>
    /// Registers a provider of built-in roles. Adding the same provider twice registers it once.
    /// Registers the <see cref="BuiltInRoleCatalog"/> that merges every provider, if it is not registered yet.
    /// </summary>
    /// <typeparam name="TProvider">The provider; it needs a public parameterless constructor so tests can create it.</typeparam>
    /// <param name="services">The service collection.</param>
    public static IServiceCollection AddBuiltInRoles<TProvider>(this IServiceCollection services)
        where TProvider : class, IBuiltInRoleProvider, new()
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBuiltInRoleProvider, TProvider>());
        services.AddBuiltInRoleCatalog();
        return services;
    }

    /// <summary>Registers the (possibly empty) catalogue of built-in roles, once.</summary>
    /// <param name="services">The service collection.</param>
    internal static IServiceCollection AddBuiltInRoleCatalog(this IServiceCollection services)
    {
        services.TryAddSingleton(sp => new BuiltInRoleCatalog(sp.GetServices<IBuiltInRoleProvider>()));
        return services;
    }
}
