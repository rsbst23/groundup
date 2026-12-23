using GroundUp.Api;
using GroundUp.Auth.Api;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Authorization;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Data.Postgres;
using GroundUp.Events;
using GroundUp.Security;
using GroundUp.Security.Data.Postgres;
using GroundUp.Services;
using GroundUp.Services.Scopes;
using GroundUp.Services.Settings;
using GroundUp.Tests.Host.Data;
using GroundUp.Tests.Host.Documents;
using GroundUp.Tests.Host.Permissions;
using GroundUp.Tests.Host.Teams;
using GroundUp.Tests.Host.TestItems;

namespace GroundUp.Tests.Host;

/// <summary>
/// The framework's test host (GU-115): registers every GroundUp module the way an application does,
/// with a neutral level <c>team</c> under Tenant and a test entity <see cref="TestItem"/>, so the
/// framework's integration tests do not run on a real application. In a namespace, so its
/// <c>Program</c> never clashes with an application's top-level one.
/// </summary>
public partial class Program
{
    /// <summary>Starts the host.</summary>
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // Tests replace the DbContexts with their containers; this only has to parse
        var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
            ?? "Host=localhost;Database=groundup_tests_host;Username=postgres;Password=postgres";

        builder.Services.AddGroundUpPostgres<HostDbContext>(connectionString);
        builder.Services.AddGroundUpEvents();
        builder.Services.AddGroundUpServices(typeof(Program).Assembly);
        builder.Services.AddGroundUpApi();
        builder.Services.AddGroundUpScopes(levels => levels.AddLevel(
            TeamScopeHierarchy.Key, "Team", ScopeLevelKeys.Tenant, inheritsRoles: false,
            description: "A team inside a tenant; access is granted per team."));
        builder.Services.AddScopeHierarchy<TeamScopeHierarchy>();
        builder.Services.AddGroundUpSettings();
        builder.Services.AddGroundUpBootstrap(builder.Configuration);
        builder.Services.AddGroundUpSetup(builder.Configuration);
        builder.Services.AddGroundUpAuthPostgres(connectionString);
        builder.Services.AddGroundUpAuth(builder.Configuration);
builder.Services.AddPermissionDefinitions<TestHostPermissions>();
        builder.Services.AddGroundUpAuthApi();
        builder.Services.AddGroundUpAuthKeycloak();
        builder.Services.AddAuthorized<ISettingsAdminService, SettingsAdminService>();

        builder.Services.AddScoped<IBaseRepository<TestItemDto>, TestItemRepository>();
        builder.Services.AddScoped<TestItemService>();
        builder.Services.AddScoped<IBaseRepository<TeamDto>, TeamRepository>();
        builder.Services.AddScoped<TeamService>();
        // GU-40: documents in nested folders of a team, secured by object-level grants
        builder.Services.AddGroundUpSecurity(security => security
            .Container<Folder>(c => c
                .Parent(f => f.ParentId)
                .Scope(f => f.TeamId, TeamScopeHierarchy.Key)
                .Named(() => "folder", () => "folders"))
            .Secure<Document>(s => s
                .Scope(d => d.TeamId, TeamScopeHierarchy.Key)
                .AccessKey(d => d.FolderId)
                .InContainer<Folder>()
                .Permissions(TestHostPermissions.DocumentsRead, TestHostPermissions.DocumentsCreate,
                    TestHostPermissions.DocumentsUpdate, TestHostPermissions.DocumentsDelete)));
        builder.Services.AddGroundUpSecurityPostgres<HostDbContext>();
        builder.Services.AddScoped<DocumentRepository>();
        builder.Services.AddScoped<DocumentService>();

        builder.Services.AddControllers();
        builder.Services.AddHealthChecks().AddNpgSql(connectionString, name: "postgres");

        var app = builder.Build();
        app.UseGroundUpSecurityHeaders();
        app.UseGroundUpMiddleware();
        app.UseGroundUpAuth();
        app.MapControllers();
        app.MapHealthChecks("/health");
        app.Run();
    }
}