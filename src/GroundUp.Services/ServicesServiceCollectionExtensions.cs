using System.Reflection;
using FluentValidation;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Services.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GroundUp.Services;

/// <summary>
/// Extension methods for registering GroundUp service layer dependencies
/// in the Microsoft DI container.
/// </summary>
public static class ServicesServiceCollectionExtensions
{
    /// <summary>
    /// Scans the specified assembly for FluentValidation <see cref="IValidator{T}"/>
    /// implementations and registers them as scoped services in the DI container.
    /// </summary>
    /// <param name="services">The service collection to add validators to.</param>
    /// <param name="assembly">The assembly to scan for validator implementations.</param>
    /// <returns>The <see cref="IServiceCollection"/> for method chaining.</returns>
    public static IServiceCollection AddGroundUpServices(
        this IServiceCollection services,
        Assembly assembly)
    {
        services.AddValidatorsFromAssembly(assembly, ServiceLifetime.Scoped);
        // GU-123: services read the correlation ID without the API module (SDK use)
        services.TryAddSingleton<ICorrelationContext, CorrelationContext>();

        // GU-125: the stored events (an Events page); every event unless the auth module checks events.read
        services.TryAddScoped<IEventsService, EventsService>();
        services.TryAddScoped<IScopeWideAuthorizer, AllowAllScopeWideAuthorizer>();
        return services;
    }
}
