using GroundUp.Auth.Services.Invitations;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using GroundUp.Events.Outbox;
using ProjectTracker.Api.Dtos;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ProjectTracker.Api.Dev;

/// <summary>
/// The sample app's Development-only tools (GU-90): the dev mailbox for invitation emails and the
/// accept-URL seed; GU-125: the assignment notice that answers issue events, and failing a listener on purpose.
/// Not part of the framework.
/// </summary>
public static class ProjectTrackerDevToolsServiceCollectionExtensions
{
    /// <summary>
    /// In Development, keeps invitation emails in a <see cref="DevMailbox"/> (shown by
    /// <c>GET /api/dev/invitation-emails</c>) instead of the framework's logging sender, and seeds the
    /// accept URL. Outside Development it registers nothing. Call after <c>AddGroundUpAuth</c>.
    /// </summary>
    public static IServiceCollection AddProjectTrackerDevTools(this IServiceCollection services, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        if (!environment.IsDevelopment())
        {
            return services;
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<DevMailbox>();
        // AddGroundUpAuth registers the default sender with TryAdd, so replace it here
        services.Replace(ServiceDescriptor.Scoped<IInvitationEmailSender, DevMailboxInvitationEmailSender>());
        // GU-125: something that responds to issue events (through the outbox), and the faults for the retries demo
        services.AddScoped<IDurableEventHandler<EntityCreatedEvent<IssueDto>>, IssueAssignedNotice>();
        services.AddScoped<IDurableEventHandler<EntityUpdatedEvent<IssueDto>>, IssueAssignedNotice>();
        services.AddSingleton<DevListenerFaults>();
        services.AddSingleton<IOutboxDeliveryFilter>(sp => sp.GetRequiredService<DevListenerFaults>());

        services.AddScoped<IDataSeeder, DevSettingsSeeder>();
        services.AddScoped<IDataSeeder, DemoSettingsSeeder>();
        return services;
    }
}
