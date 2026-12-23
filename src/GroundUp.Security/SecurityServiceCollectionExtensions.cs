using FluentValidation;
using GroundUp.Core.Security;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using GroundUp.Security.Core.Dtos;
using GroundUp.Security.Core.Validators;
using GroundUp.Security.Events;
using GroundUp.Security.Core;
using GroundUp.Security.Core.Configuration;
using GroundUp.Security.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GroundUp.Security;

/// <summary>Registers object-level security (GU-40).</summary>
public static class SecurityServiceCollectionExtensions
{
    /// <summary>
    /// Names what the app secures and registers the module:
    /// <c>AddGroundUpSecurity(security =&gt; security.Container&lt;Area&gt;(...).Secure&lt;Issue&gt;(...))</c>. Access is
    /// resolved by the auth module when it is added (in either order); without it every secured type is Off. The data
    /// side is <c>AddGroundUpSecurityPostgres&lt;TContext&gt;()</c>.
    /// </summary>
    public static IServiceCollection AddGroundUpSecurity(this IServiceCollection services, Action<SecurityBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new SecurityBuilder();
        configure(builder);
        services.AddSingleton(builder.Build());
        services.TryAddSingleton<IRecordAccessScope, RecordAccessScope>();
        services.TryAddScoped<IRecordAccessResolver, SecurityOffRecordAccessResolver>();
        services.TryAddScoped<IAccessGrantTargets, NoAccessGrantTargets>();
        services.TryAddScoped<IAccessModeProvider, SettingsAccessModeProvider>();
        services.TryAddScoped<RecordSecurity>();
        services.TryAddScoped<IAccessGrantService, AccessGrantService>();
        services.TryAddScoped<IValidator<GrantAccessRequest>, GrantAccessRequestValidator>();
        services.AddScoped<IDurableEventHandler<AccessApplyRequestedEvent>, AccessApplyListener>();
        services.AddScoped<IDataSeeder, SecuritySettingsSeeder>();
        return services;
    }
}
