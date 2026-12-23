using GroundUp.Auth.Services.Enterprise;
using FluentValidation;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Permissions;
using GroundUp.Auth.Core.Validators;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Authorization;
using GroundUp.Auth.Services.Bootstrap;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Auth.Services.EventHandlers;
using GroundUp.Auth.Services.Identity;
using GroundUp.Auth.Services.Invitations;
using GroundUp.Auth.Services.JoinLinks;
using GroundUp.Auth.Services.Membership;
using GroundUp.Auth.Services.Policies;
using GroundUp.Auth.Services.Revocation;
using GroundUp.Auth.Services.Roles;
using GroundUp.Auth.Services.Session;
using GroundUp.Auth.Services.Authorization;
using GroundUp.Auth.Services.Settings;
using GroundUp.Auth.Services.Token;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Security;
using GroundUp.Events;
using GroundUp.Services.Scopes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GroundUp.Auth.Services;

/// <summary>
/// Extension methods for registering all GroundUp auth service layer components
/// in the dependency injection container.
/// </summary>
public static class AuthServiceCollectionExtensions
{
    /// <summary>
    /// Registers all auth service layer components: <see cref="IPermissionService"/>,
    /// <see cref="ICurrentUser"/> (JWT-based), <see cref="ITenantContext"/> (JWT-based),
    /// cache invalidation event handlers, and <see cref="AuthOptions"/> configuration.
    /// Binds <see cref="AuthOptions"/> from the "GroundUp:Auth" configuration section.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddGroundUpAuth(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AuthOptions>(configuration.GetSection("GroundUp:Auth"));
        AddOptionsValidation(services);

        RegisterCoreServices(services);

        return services;
    }

    /// <summary>
    /// Registers all auth service layer components with an explicit configuration action
    /// for <see cref="AuthOptions"/>. Use this overload when configuration is not file-based.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">An action to configure <see cref="AuthOptions"/>.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddGroundUpAuth(this IServiceCollection services, Action<AuthOptions> configure)
    {
        services.Configure(configure);
        AddOptionsValidation(services);

        RegisterCoreServices(services);

        return services;
    }

    /// <summary>
    /// Registers data-annotation–free validation rules for <see cref="AuthOptions"/>.
    /// Validation fires during host startup via <c>ValidateOnStart</c>, so missing or
    /// undersized signing keys fail fast at boot rather than on the first request.
    /// </summary>
    private static void AddOptionsValidation(IServiceCollection services)
    {
        services.AddOptions<AuthOptions>()
            .Validate(options =>
            {
                if (string.IsNullOrWhiteSpace(options.JwtSigningKey))
                {
                    return false;
                }

                // HMAC-SHA256 requires at least 256 bits per RFC 4868
                var keyByteCount = System.Text.Encoding.UTF8.GetByteCount(options.JwtSigningKey);
                return keyByteCount >= ConfigurationSigningKeyProvider.MinimumKeyBytes;
            },
            $"AuthOptions.JwtSigningKey must be configured and at least {ConfigurationSigningKeyProvider.MinimumKeyBytes} bytes ({ConfigurationSigningKeyProvider.MinimumKeyBytes * 8} bits) when UTF-8 encoded for HMAC-SHA256.")
            .Validate(options => options.AbsoluteSessionLifetimeMinutes > 0,
                "AuthOptions.AbsoluteSessionLifetimeMinutes must be greater than 0.")
            .Validate(options => options.AbsoluteSessionLifetimeMinutes >= options.TokenExpirationMinutes,
                "AuthOptions.AbsoluteSessionLifetimeMinutes must be greater than or equal to TokenExpirationMinutes.")
            .Validate(options => options.CleanupIntervalMinutes > 0,
                "AuthOptions.CleanupIntervalMinutes must be greater than 0.")
            .Validate(options => options.RetentionDays >= 0,
                "AuthOptions.RetentionDays must be 0 or greater.")
            .ValidateOnStart();
    }

    private static void RegisterCoreServices(IServiceCollection services)
    {
        // Infrastructure
        services.AddMemoryCache();
        services.AddHttpContextAccessor();

        // Permission service
        services.AddScoped<IPermissionService, PermissionService>();
        // The framework's permissions (GU-118): declared like an application's, merged into one catalogue,
        // seeded by DefaultPermissionSeeder and checked at startup
        services.AddPermissionDefinitions<AuthPermissionDefinitions>();
        services.AddPermissionDefinitions<SettingsPermissionDefinitions>();
        services.AddPermissionDefinitions<EventsPermissionDefinitions>();
        services.AddPermissionDefinitions<AuditPermissionDefinitions>();
        services.AddPermissionDefinitions<SecurityPermissionDefinitions>();
        services.AddHostedService<PermissionCatalogStartupValidator>();
        // Roles an application defines in code (GU-113): none unless it registers a provider
        services.AddBuiltInRoleCatalog();
        // Per-tenant versions of cached permission sets; policy changes bump them (GU-96)
        services.AddSingleton<PermissionCacheVersions>();

        // Token and session services
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IAuthSessionService, AuthSessionService>();
        services.TryAddScoped<ISigningKeyProvider, ConfigurationSigningKeyProvider>();

        // JWT-based identity for HTTP scenarios.
        // ICurrentUser: registered here as JwtCurrentUser (claims-based).
        // ITenantContext: NOT registered here — it is owned by AddGroundUpApi() which registers
        //   the concrete TenantContext + ITenantContext alias. The RequestScopeResolutionMiddleware
        //   hydrates the concrete TenantContext from the request's scope or the JWT 'tid' claim
        //   (GU-112), so repositories reading ITenantContext see the same instance. SDK-only
        //   consumers (no HTTP) register SystemTenantContext explicitly.
        services.AddScoped<ICurrentUser, JwtCurrentUser>();

        // Scopes (GU-105): the levels and chains, and the current scope from the token's scp claim
        // (replacing the tenant-or-System default, whatever the call order)
        services.AddGroundUpScopes();
        services.RemoveAll<ICurrentScope>();
        services.AddScoped<ICurrentScope, JwtCurrentScope>();
        // GU-112: the scope a request names (X-GroundUp-Scope), checked by the resolution middleware
        services.AddScoped<RequestScope>();
        services.AddScoped<IRequestScopeResolver, RequestScopeResolver>();

        // Cache invalidation event handlers
        services.AddScoped<IEventHandler<EntityCreatedEvent<UserRoleDto>>, UserRoleChangedHandler>();
        services.AddScoped<IEventHandler<EntityDeletedEvent<UserRoleDto>>, UserRoleChangedHandler>();
        services.AddScoped<IEventHandler<EntityCreatedEvent<RolePolicyDto>>, RolePolicyChangedHandler>();
        services.AddScoped<IEventHandler<EntityDeletedEvent<RolePolicyDto>>, RolePolicyChangedHandler>();
        services.AddScoped<IEventHandler<EntityCreatedEvent<PolicyPermissionDto>>, PolicyPermissionChangedHandler>();
        services.AddScoped<IEventHandler<EntityDeletedEvent<PolicyPermissionDto>>, PolicyPermissionChangedHandler>();

        // AuthFlowState services
        services.AddScoped<IAuthFlowStateService, AuthFlowStateService>();
        services.AddScoped<IValidator<InitiateAuthFlowRequest>, InitiateAuthFlowRequestValidator>();
        services.AddScoped<IValidator<CreateOrganizationRequestDto>, CreateOrganizationRequestDtoValidator>();

        // Bootstrap services
        services.AddScoped<IIdentityBootstrapService, IdentityBootstrapService>();

        // Session timeouts from settings, with the tenant-not-above-System rule on write
        services.AddScoped<ISessionPolicyProvider, SessionPolicyProvider>();
        services.AddScoped<ISettingWriteValidator, SessionPolicyWriteValidator>();
        services.AddScoped<CallbackSessionGuard>();

        // Settings authorization. Replaces the allow-all default registered by AddGroundUpSettings(),
        // whatever the call order. An application or module that wants its own authorizer registers
        // it after this call.
        services.Replace(ServiceDescriptor.Scoped<ISettingsAuthorizer, SettingsAuthorizer>());
        // GU-125: events.read and events.retry decide which stored events the caller sees
        services.Replace(ServiceDescriptor.Scoped<IScopeWideAuthorizer, ScopeWideAuthorizer>());
        // GU-40: who may see and act on secured records. Replaces the security module's default (security Off)
        // whatever the call order; the access scope (system or as-user blocks) is shared with it.
        services.TryAddSingleton<IRecordAccessScope, RecordAccessScope>();
        services.Replace(ServiceDescriptor.Scoped<IRecordAccessResolver, RecordAccessResolver>());
        services.Replace(ServiceDescriptor.Scoped<IAccessGrantTargets, AccessGrantTargets>());
        // The settings tree's children a caller is a member of (GU-91), from the scope directory
        services.Replace(ServiceDescriptor.Scoped<ISettingsScopeBrowser, MemberSettingsScopeBrowser>());

        // Auth dispatcher services (Phase 10C)
        services.AddScoped<IAuthCookieWriter, AuthCookieWriter>();
        services.AddScoped<IHostTenantResolver, HostTenantResolver>();
        services.AddScoped<HostResolvedTenant>();
        services.AddScoped<IAuthUrlBuilder, AuthUrlBuilderService>();
        services.AddScoped<IAuthFlowService, AuthFlowService>();
        services.AddScoped<IFlowHandler, NewOrganizationFlowHandler>();
        services.AddScoped<LoginFlowHandler>();
        services.AddScoped<IFlowHandler>(sp => sp.GetRequiredService<LoginFlowHandler>());
        services.AddScoped<IFlowHandler, SystemLoginFlowHandler>();
        services.AddScoped<IFlowHandler, SimpleSignupFlowHandler>();
        services.AddScoped<LastAdminGuard>();
        services.AddScoped<ScopeAccessRevoker>();
        // Removing or leaving a membership ends the memberships below it (GU-105)
        services.AddScoped<MembershipCascade>();
        services.AddScoped<IMembershipService, MembershipService>();
        // Access when a scope is created or deleted (GU-105): the creator's membership and Admin role, cleanup
        services.AddScoped<GroundUp.Auth.Services.Scopes.ScopeLifecycleService>();
        services.AddScoped<GroundUp.Auth.Services.Scopes.IScopeLifecycleService>(sp => sp.GetRequiredService<GroundUp.Auth.Services.Scopes.ScopeLifecycleService>());
        // The levels and the scopes under a scope, for pickers (GU-105 task 10)
        services.AddScoped<GroundUp.Auth.Services.Scopes.IScopeDirectoryService, GroundUp.Auth.Services.Scopes.ScopeDirectoryService>();
        // A scope's implicit role: the parent's members hold a role there (GU-116)
        services.AddScoped<GroundUp.Auth.Services.Scopes.IScopeAccessService, GroundUp.Auth.Services.Scopes.ScopeAccessService>();
        services.AddScoped<GroundUp.Auth.Services.Roles.IBuiltInRoleResolver, GroundUp.Auth.Services.Roles.BuiltInRoleResolver>();
        services.AddScoped<GroundUp.Auth.Services.Scopes.IScopePeopleService, GroundUp.Auth.Services.Scopes.ScopePeopleService>();
        services.AddScoped<GroundUp.Auth.Services.Scopes.ImplicitAccess>();
        services.AddScoped<GroundUp.Auth.Services.Scopes.OpenableChildren>();
        services.AddScoped<GroundUp.Auth.Services.Scopes.HeldImplicitRole>();
        services.AddScoped<IOrganizationProvisioningService, OrganizationProvisioningService>();
        // Role assignment (GU-68): one class behind the public, rule-checked IUserRoleService and the
        // internal system path IRoleGrantWriter. Applications add rules as IRoleAssignmentRule.
        services.AddScoped<RoleGrantPolicy>();
        // The escalation guard (GU-96): callers only grant permissions they hold
        services.AddScoped<PermissionHoldGuard>();
        services.AddScoped<UserRoleService>();
        services.AddScoped<IUserRoleService>(sp => sp.GetRequiredService<UserRoleService>());
        services.AddScoped<IRoleGrantWriter>(sp => sp.GetRequiredService<UserRoleService>());
        services.AddScoped<DefaultRoleAssigner>();
        // One resolver for every sign-in flow: finds the user and claims pending users
        services.AddScoped<SignInUserResolver>();
        // Member administration, behind the authorization proxy (permissions on the interface)
        services.AddAuthorized<IMemberManagementService, MemberManagementService>();
        // Role administration (GU-95), behind the authorization proxy
        services.AddScoped<IValidator<CreateRoleDto>, CreateRoleDtoValidator>();
        services.AddScoped<IValidator<UpdateRoleDto>, UpdateRoleDtoValidator>();
        services.AddAuthorized<IRoleService, RoleService>();
        // Policies and the permission catalogue (GU-96), behind the authorization proxy
        services.AddScoped<IValidator<CreatePolicyDto>, CreatePolicyDtoValidator>();
        services.AddScoped<IValidator<UpdatePolicyDto>, UpdatePolicyDtoValidator>();
        services.AddScoped<IValidator<SetPolicyPermissionsDto>, SetPolicyPermissionsDtoValidator>();
        services.AddAuthorized<IPolicyService, PolicyService>();
        // Invitations (GU-68). The logging email sender is a placeholder until Notifications (GU-64);
        // an application replaces it by registering its own IInvitationEmailSender.
        services.AddScoped<IValidator<CreateInvitationDto>, CreateInvitationDtoValidator>();
        services.TryAddScoped<IInvitationEmailSender, LoggingInvitationEmailSender>();
        services.AddAuthorized<IInvitationService, InvitationService>();
        // Accepting invitations: the public start (the token is the credential) and the callback
        services.AddScoped<IInvitationAcceptanceService, InvitationAcceptanceService>();
        services.AddScoped<InvitationAcceptor>();
        services.AddScoped<EnterpriseSignIn>();
        services.AddScoped<IValidator<OrganizationSignInDto>, OrganizationSignInDtoValidator>();
        services.AddAuthorized<IOrganizationSignInService, OrganizationSignInService>();
        services.AddScoped<IFlowHandler, InvitationFlowHandler>();

        // Enterprise organizations (GU-69): a realm each, the first admin invited by email. The service checks who
        // may create one itself (a setting decides), so it is not wrapped by AddAuthorized
        services.AddScoped<IValidator<CreateEnterpriseOrganizationDto>, CreateEnterpriseOrganizationDtoValidator>();
        services.AddScoped<FirstAdminInvitations>();
        services.AddScoped<IEnterpriseOrganizationService, EnterpriseOrganizationService>();
        services.AddScoped<EnterpriseRealmSettingsResolver>();
        services.AddScoped<EnterpriseRealmMaintenance>();
        // Unfinished creations removed and realms kept in step with the settings (design §9, §9a)
        services.AddHostedService<EnterpriseProvisioningSweeper>();
        services.AddScoped<IEventHandler<SettingChangedEvent>, EnterpriseRealmSettingsSync>();
        // GU-69 part 2: the first admin's acceptance closes the realm's registration (the sweep retries); TenantAdmins
        // may manage the realm's identity providers in its console, kept in step on acceptances and role changes
        services.AddScoped<EnterpriseConsoleRights>();
        services.AddScoped<IEventHandler<Events.InvitationAccepted>, EnterpriseInvitationAcceptedHandler>();
        services.AddScoped<IEventHandler<EntityCreatedEvent<UserRoleDto>>, EnterpriseConsoleRightsSync>();
        services.AddScoped<IEventHandler<EntityDeletedEvent<UserRoleDto>>, EnterpriseConsoleRightsSync>();
        // Join links (GU-68): admin service behind the proxy, public start, callback
        services.AddScoped<IValidator<CreateJoinLinkDto>, CreateJoinLinkDtoValidator>();
        services.AddAuthorized<IJoinLinkService, JoinLinkService>();
        services.AddScoped<IJoinLinkAcceptanceService, JoinLinkAcceptanceService>();
        services.AddScoped<IFlowHandler, JoinLinkFlowHandler>();

        // Token revocation (GU-71). In-memory and per process until the caching module (Phase 15, GU-47).
        // TimeProvider.System on purpose: the cutoff must use the clock that stamps iat on tokens, not
        // whatever TimeProvider the container holds. TryAdd so an application can register a shared store.
        services.TryAddSingleton<ITokenRevocationStore>(_ => new InMemoryTokenRevocationStore(TimeProvider.System));
        services.AddHostedService<TokenRevocationStartupValidator>();

        // Startup checks on cookie settings (CookieSecure outside Development, single-label domain)
        services.AddHostedService<AuthCookieStartupValidator>();

        // Stops startup when the settings services or the auth admin services are not wrapped by AddAuthorized
        services.AddHostedService<SettingsAuthorizationStartupValidator>();

        // Cleanup sweeper (hosted service)
        services.AddHostedService<AuthFlowStateCleanupSweeper>();

        // GU-117: slugs no organization may have, and a warning for existing ones
        services.AddSingleton(sp => new ReservedSlugs(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AuthOptions>>()));

        // GU-143: the default client key provider; key-service packages add theirs the same way, one per name
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IClientKeyProvider, DatabaseClientKeyProvider>());
        // TimeProvider.System on purpose, as for the revocation store: assertion times must match the identity provider's clock
        services.AddSingleton(sp => new ActiveClientKeyCache(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<AuthOptions>>(),
            TimeProvider.System));
        services.AddSingleton<IClientAssertionSigner>(sp => new ClientAssertionSigner(
            sp.GetRequiredService<ActiveClientKeyCache>(),
            sp.GetServices<IClientKeyProvider>(),
            TimeProvider.System,
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ClientAssertionSigner>>()));
        // The publisher comes from the identity provider package; without one the rotation does nothing (G17)
        services.AddScoped(sp => new ClientKeyRotator(
            sp.GetRequiredService<IClientKeyRepository>(),
            sp.GetRequiredService<IEnterpriseOrganizationRepository>(),
            sp.GetRequiredService<GroundUp.Data.Abstractions.IUnitOfWork>(),
            sp.GetRequiredService<ISettingsService>(),
            sp.GetServices<IClientKeyProvider>(),
            sp.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<AuthOptions>>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ClientKeyRotator>>(),
            sp.GetService<IClientKeyPublisher>()));
        services.AddHostedService<ClientKeyRotationSweeper>();
        services.AddScoped<PublishedClientKeys>();
        // The setup wizard (GroundUp.Services) reaches the keys through this Core seam
        services.AddScoped<ISetupClientKeys, SetupClientKeys>();
        // System Admins' list, Rotate now and import (design §8); the health check's view of the table (§8, G11)
        services.AddScoped<IClientKeyAdministrationService, ClientKeyAdministrationService>();
        services.AddScoped<IClientKeyHealthService, ClientKeyHealthService>();
        services.AddHostedService<ReservedSlugStartupCheck>();
    }
}
