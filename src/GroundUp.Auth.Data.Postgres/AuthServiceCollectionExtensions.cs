using GroundUp.Auth.Core.Permissions;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Data.Postgres.Scopes;
using GroundUp.Auth.Data.Postgres.Seeders;
using GroundUp.Auth.Repositories;
using GroundUp.Auth.Repositories.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Data.Abstractions;
using GroundUp.Data.Postgres;
using GroundUp.Data.Postgres.Interceptors;
using GroundUp.Data.Postgres.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GroundUp.Auth.Data.Postgres;

/// <summary>
/// Extension methods for registering GroundUp Auth Postgres infrastructure
/// with the dependency injection container.
/// </summary>
public static class AuthServiceCollectionExtensions
{
    /// <summary>
    /// Registers the GroundUp Auth Postgres infrastructure: AuthDbContext with Npgsql,
    /// audit and soft delete interceptors, and all auth repository implementations.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">The Postgres connection string for the auth database.</param>
    /// <returns>The service collection for method chaining.</returns>
    public static IServiceCollection AddGroundUpAuthPostgres(
        this IServiceCollection services,
        string connectionString)
    {
        // Register interceptors as singletons (idempotent — may already be registered by core)
        services.TryAddSingleton<AuditableInterceptor>();
        services.TryAddSingleton<SoftDeleteInterceptor>();

        // Register AuthDbContext with Npgsql and interceptors
        services.AddDbContext<AuthDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString);
            options.AddInterceptors(
                sp.GetRequiredService<AuditableInterceptor>(),
                sp.GetRequiredService<SoftDeleteInterceptor>());
        });

        // The System and Tenant level ids the scoped auth rows are written with (GU-105)
        services.TryAddScoped<AuthScopeLevels>();

        // Register all repository implementations as scoped using factory pattern.
        // Repositories take DbContext as their constructor parameter, so we resolve
        // AuthDbContext specifically and pass it to avoid conflicts with other DbContexts.
        services.AddScoped<IUserRepository>(sp =>
            new UserRepository(sp.GetRequiredService<AuthDbContext>()));

        services.AddScoped<ITenantRepository>(sp =>
            new TenantRepository(
                sp.GetRequiredService<AuthDbContext>(),
                sp.GetRequiredService<ITenantContext>()));

        services.AddScoped<IRoleRepository>(sp =>
            new RoleRepository(
                sp.GetRequiredService<AuthDbContext>(),
                sp.GetRequiredService<ITenantContext>(),
                sp.GetRequiredService<AuthScopeLevels>(),
                sp.GetService<ICurrentScope>()));

        services.AddScoped<IPolicyRepository>(sp =>
            new PolicyRepository(
                sp.GetRequiredService<AuthDbContext>(),
                sp.GetRequiredService<ITenantContext>(),
                sp.GetRequiredService<AuthScopeLevels>(),
                sp.GetService<ICurrentScope>()));

        services.AddScoped<IPermissionRepository>(sp =>
            new PermissionRepository(sp.GetRequiredService<AuthDbContext>(), sp.GetRequiredService<PermissionCatalog>()));

        services.AddScoped<IUserTenantRepository>(sp =>
            new UserTenantRepository(
                sp.GetRequiredService<AuthDbContext>(),
                sp.GetRequiredService<ITenantContext>(),
                sp.GetRequiredService<AuthScopeLevels>()));

        services.AddScoped<IUserRoleRepository>(sp =>
            new UserRoleRepository(
                sp.GetRequiredService<AuthDbContext>(),
                sp.GetRequiredService<ITenantContext>(),
                sp.GetRequiredService<AuthScopeLevels>()));

        // Invitations (GU-68): explicit tenant on every call, looked up by token before a tenant is selected
        services.AddScoped<IInvitationRepository>(sp =>
            new InvitationRepository(sp.GetRequiredService<AuthDbContext>()));

        services.AddScoped<IJoinLinkRepository>(sp =>
            new JoinLinkRepository(sp.GetRequiredService<AuthDbContext>()));

        // Enterprise organizations (GU-69): the creation lock, the Provisioning tenant and its cleanup
        services.AddScoped<IEnterpriseOrganizationRepository>(sp =>
            new EnterpriseOrganizationRepository(
                sp.GetRequiredService<AuthDbContext>(),
                sp.GetRequiredService<IUniqueConstraintDetector>()));
        services.AddScoped<IClientKeyRepository>(sp =>
            new ClientKeyRepository(
                sp.GetRequiredService<AuthDbContext>(),
                sp.GetRequiredService<IUniqueConstraintDetector>()));

        // AuthFlowState repository (not tenant-scoped)
        services.AddScoped<IAuthFlowStateRepository>(sp =>
            new AuthFlowStateRepository(sp.GetRequiredService<AuthDbContext>()));

        // Memberships at any scope (GU-105): the subtree in one recursive query and FOR UPDATE row locks
        services.AddScoped<IMembershipTreeQuery>(sp =>
            new MembershipTreeQuery(sp.GetRequiredService<AuthDbContext>()));
        services.AddScoped<IMembershipRepository>(sp =>
            new MembershipRepository(
                sp.GetRequiredService<AuthDbContext>(),
                sp.GetRequiredService<IMembershipTreeQuery>()));


        // A deleted scope's memberships, assignments, roles and policies (GU-105 scope lifecycle)
        services.AddScoped<IScopeCleanupRepository>(sp =>
            new ScopeCleanupRepository(
                sp.GetRequiredService<AuthDbContext>(),
                sp.GetRequiredService<IMembershipTreeQuery>()));

        // The members of a parent scope holding a role at a scope (GU-116)
        services.AddScoped<IScopeImplicitRoleRepository>(sp =>
            new ScopeImplicitRoleRepository(
                sp.GetRequiredService<AuthDbContext>(),
                sp.GetRequiredService<IUniqueConstraintDetector>()));
        // The Tenant level's scope hierarchy (GU-105); takes precedence over the settings module's stand-in
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScopeHierarchy, TenantScopeHierarchy>(sp =>
            new TenantScopeHierarchy(sp.GetRequiredService<AuthDbContext>())));

        // Unit of Work for transactional operations (e.g., NewOrganizationFlowHandler)
        services.AddScoped<IUnitOfWork, AuthDbContextUnitOfWork>();

        // GU-125: auth's outbox (AuthOutboxEvents); a transaction above stores its events there
        services.AddGroundUpOutboxStore<AuthDbContext>(isDefault: false);

        // Provider-specific error detection, used by repositories that react to duplicates
        services.TryAddSingleton<IUniqueConstraintDetector, PostgresUniqueConstraintDetector>();

        // First-run setup (system-level reads and the first System Admin), used by IdentityBootstrapService
        services.AddScoped<IIdentityBootstrapRepository>(sp =>
            new IdentityBootstrapRepository(
                sp.GetRequiredService<AuthDbContext>(),
                sp.GetRequiredService<IUniqueConstraintDetector>(),
                sp.GetRequiredService<AuthScopeLevels>()));

        // GU-104: the auth schema is migrated at startup, with the app's (before the seeders below run)
        services.AddScoped<IDatabaseMigrator, AuthDatabaseMigrator>();

        // Auth data seeders — discovered and run by DataSeederRunner on startup
        services.AddScoped<IDataSeeder, DefaultPermissionSeeder>();
        services.AddScoped<IDataSeeder, LevelAdminSeeder>();
        services.AddScoped<IDataSeeder, BuiltInRoleSeeder>();
        services.AddScoped<IDataSeeder, DefaultAuthSettingsSeeder>();
        services.AddScoped<IDataSeeder, RetiredClientSecretSettingsSeeder>();

        return services;
    }
}
