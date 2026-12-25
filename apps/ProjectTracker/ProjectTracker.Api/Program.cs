using GroundUp.Api;
using GroundUp.Audit;
using GroundUp.Audit.Data.Postgres;
using GroundUp.Auth.Api;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Observability;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Authorization;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Data.Postgres;
using GroundUp.Events;
using GroundUp.Events.Outbox;
using GroundUp.Core.Security;
using Microsoft.Extensions.DependencyInjection.Extensions;
using GroundUp.Security;
using GroundUp.Security.Data.Postgres;
using GroundUp.Security.Events;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Dev;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Api.Repositories;
using ProjectTracker.Api.Scopes;
using ProjectTracker.Api.Services;
using GroundUp.Services;
using GroundUp.Services.Scopes;
using GroundUp.Services.Settings;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Host=localhost;Port=5432;Database=project_tracker;Username=project_tracker;Password=project_tracker_dev";

// GU-123: Serilog under ILogger, OpenTelemetry traces and metrics. In Development the API exports to the Aspire Dashboard
// (docker compose, http://localhost:18888) and writes JSON log lines to apps/ProjectTracker/logs/ (appsettings.Development.json)
builder.AddGroundUpObservability(o => o.ServiceName = "project-tracker-api");

// GroundUp framework services
builder.Services.AddGroundUpPostgres<ProjectTrackerDbContext>(connectionString);
// GU-125: events through the outbox, every event stored (for the Events page), delivered by the worker in the app
builder.Services.AddGroundUpEvents(events => events.UseOutbox(outbox => outbox.Store = OutboxStoring.All));
// GU-39: the audit log of issues and projects, from their events, on the app's database (its table is migrated at startup)
// GU-40: the grants on areas are audited too (who gave or took a role's policy on an area)
builder.Services.AddGroundUpAudit(audit => audit
    .Record<IssueDto>()
    .Record<ProjectDto>()
    .Event<AccessGrantedEvent>(e => AccessGrantAudit.Granted(e))
    .Event<AccessRevokedEvent>(e => AccessGrantAudit.Revoked(e)));
builder.Services.AddGroundUpAuditPostgres(connectionString);
builder.Services.AddGroundUpServices(typeof(Program).Assembly);
builder.Services.AddGroundUpApi();
// Levels (GU-105): System and Tenant from GroundUp, plus Project Tracker's projects. Roles held in the organization do not count inside a
// project; access there is explicit, or the project's implicit role (GU-116).
builder.Services.AddGroundUpScopes(levels => levels.AddLevel(
    ProjectScopeHierarchy.Key, "Project", ScopeLevelKeys.Tenant, inheritsRoles: false,
    description: "A project inside an organization; access is granted per project."));
builder.Services.AddScopeHierarchy<ProjectScopeHierarchy>();
builder.Services.AddGroundUpSettings();
builder.Services.AddGroundUpBootstrap(builder.Configuration);
builder.Services.AddGroundUpSetup(builder.Configuration);

// GroundUp auth services
builder.Services.AddGroundUpAuthPostgres(connectionString);
builder.Services.AddGroundUpAuth(builder.Configuration);
// Project Tracker's own permissions and the roles it defines in code (GU-113)
builder.Services.AddPermissionDefinitions<ProjectTrackerPermissionDefinitions>();
builder.Services.AddBuiltInRoles<ProjectTrackerBuiltInRoles>();
// GU-117: no organization's slug may be one of the web app's top-level words (/acme/projects/WEB)
builder.Services.Configure<GroundUp.Auth.Services.Configuration.AuthOptions>(o => o.ReservedSlugs.AddRange(ProjectTracker.Api.ProjectTrackerAddresses.PageWords));
builder.Services.AddGroundUpAuthApi();
builder.Services.AddGroundUpAuthKeycloak();

// Settings authorization: wrap the settings admin service so its [RequiresPermission] and
// [RequiresSystemAdmin] attributes are enforced (lists need settings.read, changes a System Admin).
// Startup fails if this is missing while the auth module is registered. The settings service checks
// its reads and writes itself (ISettingsAuthorizer, GU-91).
builder.Services.AddAuthorized<ISettingsAdminService, SettingsAdminService>();

// Settings seeders: the sample's example settings, and its choices among GroundUp's (self-service enterprise creation)
builder.Services.AddScoped<IDataSeeder, DefaultSettingsSeeder>();
builder.Services.AddScoped<IDataSeeder, ProjectTrackerSettingsSeeder>();

// Development only: the dev mailbox for invitation emails and the accept-URL seed (GU-90)
builder.Services.AddProjectTrackerDevTools(builder.Environment);

// Project — tenant-scoped pattern: register repository interface + concrete service
builder.Services.AddScoped<ProjectAccess>();
builder.Services.AddScoped<ProjectRepository>();
builder.Services.AddScoped<IProjectRepository>(sp => sp.GetRequiredService<ProjectRepository>());
builder.Services.AddScoped<IBaseRepository<ProjectDto>>(sp => sp.GetRequiredService<ProjectRepository>());
builder.Services.AddScoped<ProjectService>();
// Issue (GU-92): its repository numbers new issues per project; the service checks access at the issue's project
builder.Services.AddScoped<IssueRepository>();
builder.Services.AddScoped<IIssueRepository>(sp => sp.GetRequiredService<IssueRepository>());
builder.Services.AddScoped<IProjectTrackerUnitOfWork, ProjectTrackerUnitOfWork>();
builder.Services.AddScoped<IssueService>();
// GU-40: areas nest inside a project; an issue's area decides who may see and change it (Explicit: an Allow on the area
// is needed, records without an area stay visible). Grants are stored beside the issues; the API is /api/access-grants
builder.Services.AddGroundUpSecurity(security => security
    .Container<Area>(c => c
        .Parent(a => a.ParentId)
        .Scope(a => a.ProjectId, ProjectScopeHierarchy.Key)
        .Named(() => "area", () => "areas"))
    .Secure<Issue>(s => s
        .Scope(i => i.ProjectId, ProjectScopeHierarchy.Key)
        .AccessKey(i => i.AreaId)
        .InContainer<Area>()
        .Permissions(ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesCreate,
            ProjectPermissionKeys.IssuesUpdate, ProjectPermissionKeys.IssuesDelete)
        .Mode(AccessMode.Explicit)
        .Recompute(RecomputeMode.Immediate)));
builder.Services.AddGroundUpSecurityPostgres<ProjectTrackerDbContext>();
// The project rule (ProjectAccess) for the records too: delegating in the organization counts as holding a project's
// permissions, never as a grant on an area
builder.Services.AddScoped<RecordAccessResolver>();
builder.Services.Replace(ServiceDescriptor.Scoped<IRecordAccessResolver>(sp =>
    ActivatorUtilities.CreateInstance<ProjectRecordAccessResolver>(sp, sp.GetRequiredService<RecordAccessResolver>())));
builder.Services.AddScoped<IAreaRepository, AreaRepository>();
builder.Services.AddScoped<AreaService>();
// GU-122: a person's stars on projects
builder.Services.AddScoped<IProjectStarRepository, ProjectStarRepository>();
builder.Services.AddScoped<ProjectStarService>();

// ASP.NET Core services
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo { Title = "Project Tracker", Version = "v1" });
    options.OperationFilter<ProjectTracker.Api.Swagger.ScopeHeaderOperationFilter>();
});

// Health checks
builder.Services.AddHealthChecks()
    .AddNpgSql(connectionString, name: "postgres");

var app = builder.Build();

// Middleware pipeline
app.UseGroundUpSecurityHeaders();
app.UseGroundUpMiddleware();
// GU-123: one log line per request, after the correlation ID is known and before the auth module can refuse it
app.UseGroundUpRequestLogging();
app.UseGroundUpAuth();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        // "Try it out" uses the auth cookie, so POSTs need a CSRF token (see SwaggerCsrfInterceptors).
        options.UseRequestInterceptor(ProjectTracker.Api.Swagger.SwaggerCsrfInterceptors.Request);
        options.UseResponseInterceptor(ProjectTracker.Api.Swagger.SwaggerCsrfInterceptors.Response);
    });
}

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();

public partial class Program { }
