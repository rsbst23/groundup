# Design: Logging and telemetry (GU-123)

Requirements: `requirements.md` (approved). The framework adds context and spans in a provider-neutral way; one new optional package, `GroundUp.Observability`, chooses Serilog and OpenTelemetry; the sample wires it and adds a local viewer.

## 1. What exists

- `CorrelationIdMiddleware` (GroundUp.Api) reads a valid `X-Correlation-Id` or makes a GUID, puts it in `HttpContext.Items["CorrelationId"]` and the response header; `ExceptionHandlingMiddleware` and `SetupController` read it from there. No `ICorrelationContext`, nothing in logs.
- The pipeline: `UseGroundUpSecurityHeaders` → `UseGroundUpMiddleware` (correlation, exceptions) → `UseGroundUpAuth` (host tenant, JWT, refresh, `RequestScopeResolutionMiddleware`, host reconciliation, CSRF) → controllers. `RequestScopeResolutionMiddleware` opens the only log scope today (`ScopeKey`, `TenantId`), and only when the request names a scope.
- 61 classes log through `ILogger<T>` with message templates. About a dozen statements write email addresses (setup wizard, identity bootstrap, sign-in resolver, Keycloak admin provisioning, the logging invitation senders).
- Keycloak is called through named `HttpClient`s. Npgsql (8.x, under EF Core 8) emits spans from its built-in `ActivitySource` "Npgsql". Background work: `AuthFlowStateCleanupSweeper` (a loop), `DataSeederRunner` and `MigrationStartupHostedService` (once at startup).
- GroundUp.Core references no package. The layer rules (`LayerRulesTests`) check the GroundUp project references of every assembly.

## 2. Packages

| Package | Gets | Depends on |
|---|---|---|
| GroundUp.Core | `ICorrelationContext`, `CorrelationContext`, `BackgroundRun`, `GroundUpTelemetry` (source and tag names) | **new:** Microsoft.Extensions.Logging.Abstractions (Microsoft's interface package, see §11 Q1) |
| GroundUp.Api | the correlation middleware opens the log scope and tags the request span | as today |
| GroundUp.Auth.Api | the request scope middleware opens the request's user, tenant and scope context | as today |
| GroundUp.Events | spans for publish and each handler | as today |
| **GroundUp.Observability** (new) | `AddGroundUpObservability`, `UseGroundUpRequestLogging`, Serilog and OpenTelemetry setup | GroundUp.Core; Serilog.AspNetCore, Serilog.Sinks.OpenTelemetry; OpenTelemetry.Extensions.Hosting, .Instrumentation.AspNetCore, .Instrumentation.Http, .Instrumentation.Runtime, .Exporter.OpenTelemetryProtocol (OpenTelemetry pinned to 1.15.x, task 4: floating 1.* resolved 1.22, which pulls Microsoft.Extensions 11 over the .NET 8 framework's; 1.15.3 also fixes GHSA-4625-4j76-fww9, open in 1.9) |

`LayerRulesTests` gets the layer **Observability** (GroundUp.Core only, like Events), and a new rule: no other production assembly references `Serilog*` or `OpenTelemetry.Exporter.*`. Npgsql's spans need no package: the source "Npgsql" is added by name.

## 3. The correlation context (Core)

```csharp
public interface ICorrelationContext { string? CorrelationId { get; } }

public sealed class CorrelationContext : ICorrelationContext   // registered as a singleton by AddGroundUpApi
{
    public string? CorrelationId => Current.Value;
    /// Makes `correlationId` current until the result is disposed; then the previous value is back.
    public static IDisposable Begin(string correlationId);
    private static readonly AsyncLocal<string?> Current = new();
}
```

- Async-local, so each request (and each background run) has its own value, and an awaited call keeps it (R1.4). `Begin` returns a restorer, so nested and sequential units never leak (R1.3).
- The correlation middleware calls `Begin(id)` around the rest of the pipeline. `ExceptionHandlingMiddleware` and `SetupController` keep reading `HttpContext.Items["CorrelationId"]`: the same value, written by the same middleware, in the API layer where `HttpContext` always exists (task 1: changing them only churned their tests). `ICorrelationContext` is for the layers without `HttpContext`.
- `GroundUpTelemetry` (static): source names `GroundUp.Events`, `GroundUp.Background`; tag names `groundup.correlation_id`, `groundup.tenant_id`, `groundup.user_id`, `groundup.scope_key`, `groundup.event_type`, `groundup.event_id`; log property names `CorrelationId`, `TenantId`, `UserId`, `ScopeKey`.

## 4. Context on log lines and spans (R2, R4.1)

| Field | Added by | When |
|---|---|---|
| `CorrelationId` | `CorrelationIdMiddleware` (GroundUp.Api): `logger.BeginScope({CorrelationId})` and the tag on `Activity.Current` | every request, first in the pipeline |
| `TraceId`, `SpanId` | the provider, from `Activity.Current` (Serilog does it natively; the built-in console logger with `ActivityTrackingOptions`) | always |
| `UserId`, `TenantId`, `ScopeKey` | `RequestScopeResolutionMiddleware` (GroundUp.Auth.Api), after authentication: one scope with the fields that are known, and the same tags on the request span | every request that passes through the auth module |

- **Scope key:** the request's `X-GroundUp-Scope` once it is resolved; else the token's default scope claim; else `tenant:{tenantId}` when there is a tenant; else none. User id from the token's user claim; tenant from `ITenantContext` as the middleware leaves it. Fields that are unknown are left out (R2.1), never empty GUIDs.
- The existing scope (only when a scope is named) is replaced by this one, opened on every path including `/auth/*` (the user and tenant of the token).
- Per request, not per session: two tabs in two scopes send two headers, so their lines differ (D4). A test proves it.

## 5. Background runs (D8, R2.4, R4.4)

```csharp
public static class BackgroundRun
{
    /// A unit of background work: a new correlation ID, a span named `name` from GroundUp.Background, and a log scope.
    public static IDisposable Start(ILogger logger, string name);
}
```

Used by `AuthFlowStateCleanupSweeper` around each sweep, `DataSeederRunner` around the seeding (one run, a child span per seeder) and `MigrationStartupHostedService` around the migration. A failure inside marks the span as failed (`ActivityStatusCode.Error`).

## 6. Event spans (R4.3)

`InProcessEventBus.PublishAsync<T>`: a span `publish {EventName}` (source GroundUp.Events) with `groundup.event_type` and `groundup.event_id`, and inside it a span `handle {EventName}` per handler with the handler's type. A handler that throws: its span gets `Error` and the exception type, and the existing error log line now carries the context. `EventName` writes generic types readably: `EntityCreatedEvent<IssueDto>`. Without a listener (no OpenTelemetry) `StartActivity` returns null and costs nothing.

## 7. `GroundUp.Observability`

```csharp
public static WebApplicationBuilder AddGroundUpObservability(this WebApplicationBuilder builder, Action<GroundUpObservabilityOptions>? configure = null);
public static IApplicationBuilder UseGroundUpRequestLogging(this IApplicationBuilder app);   // after UseGroundUpMiddleware, before UseGroundUpAuth

public sealed class GroundUpObservabilityOptions
{
    public string? ServiceName { get; set; }          // default: the application's name
    public IList<string> Sources { get; }             // more ActivitySources to trace (the app's own)
}
```

**Serilog** (`builder.Services.AddSerilog`):
- Defaults in code, then `ReadFrom.Configuration` (section `Serilog`) and `ReadFrom.Services`, so configuration overrides and a registered `ILogEventSink` is used (tests rely on that): minimum Information; `Microsoft`, `Microsoft.EntityFrameworkCore` and `System.Net.Http` at Warning; `Microsoft.Hosting.Lifetime` at Information (TESTING.md looks for "Now listening on").
- `Enrich.FromLogContext()`, the service name, and an enricher that adds `CorrelationId` from `ICorrelationContext` when an event has none (events Serilog writes itself, such as the request line).
- Console: in Development a readable line, `[12:04:31 INF] {CorrelationId} {Message}` with the exception; elsewhere `RenderedCompactJsonFormatter` (one JSON object per line, for containers and CloudWatch).
- File: when `GroundUp:Observability:LogFile` is set, compact JSON to that path (relative to the content root), rolling daily, 3 files kept. The sample sets it in Development only.
- OTLP: when `OTEL_EXPORTER_OTLP_ENDPOINT` is set, logs go there too (Serilog.Sinks.OpenTelemetry, with the trace and span ids, so the dashboard links a line to its trace).

**Request logging** (`UseSerilogRequestLogging`): one line per request, `HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0} ms`. `RequestPath` is the path without the query string. `/health` (and `/ready` where an app maps it) at Verbose (below the minimum: not written). The diagnostic context adds `UserId`, `TenantId` and `ScopeKey` at the end of the request (the scopes of §4 are closed by then) from `RequestLogContext` (Core, scoped; added in task 4), which the request scope middleware fills with the values of its log scope; the correlation enricher adds `CorrelationId`.

**OpenTelemetry** (`builder.Services.AddOpenTelemetry()`):
- Resource: the service name.
- Tracing: ASP.NET Core (not the health endpoints), HttpClient, the sources "Npgsql", `GroundUp.Events`, `GroundUp.Background` and the app's.
- Metrics: ASP.NET Core, HttpClient, runtime.
- OTLP exporter for both when `OTEL_EXPORTER_OTLP_ENDPOINT` is set; nothing exported otherwise.

**No query strings (D6, R3.2):** the ASP.NET Core instrumentation's request enrichment removes `url.query`; the HttpClient instrumentation's enrichment sets `url.full` to the address without its query. `System.Net.Http` at Warning keeps the HttpClient's own "Sending HTTP request …" lines out; `Microsoft.AspNetCore` at Warning keeps "Request starting … ?code=" out. Npgsql's spans carry the SQL text with `$1` placeholders, never values.

## 8. Personal data in log statements (R3.1)

The statements that log an email address change to the user's or invitation's id (or drop the field when there is no id yet, for example "the identity provider returned no user"): `SetupWizardService`, `IdentityBootstrapService`, `SignInUserResolver`, `KeycloakIdentityProviderAdminService`, `LoggingInvitationEmailSender` (`Recipient`), and the sample's `DevMailboxInvitationEmailSender`. The development-only accept link stays (D5). A rule test scans `src/` and `apps/` for log calls whose templates name `{Email}`, `{Recipient}`, `{DisplayName}`, `{Password}`, `{Token}`, `{AccessToken}`, `{Code}` and fails on any; an allow-list holds the one development exception with its reason.

## 9. The sample

- `Program.cs`: `builder.AddGroundUpObservability()`; `app.UseGroundUpRequestLogging()` between `UseGroundUpMiddleware()` and `UseGroundUpAuth()`. The `Logging` sections of the appsettings go (Serilog reads `Serilog`).
- `appsettings.Development.json`: `OTEL_EXPORTER_OTLP_ENDPOINT` `http://localhost:4317`, `GroundUp:Observability:LogFile` `../logs/project-tracker-.json` (that is `apps/ProjectTracker/logs/`), git-ignored.
- `docker-compose.yml`: `aspire-dashboard` (`mcr.microsoft.com/dotnet/aspire-dashboard`, a pinned tag), UI on `127.0.0.1:18888`, OTLP gRPC on `127.0.0.1:4317`, anonymous access (local only, bound to 127.0.0.1). The reset script already brings up that file; its "Next" text names the dashboard's address.
- The integration test hosts set no OTLP endpoint and no log file.

**Found while building (task 5):**
- The dashboard tag is `13.6.5`.
- Serilog is added per host with `preserveStaticLogger: true`, and the request logging takes that host's `Serilog.ILogger`. With the static `Log.Logger`, test hosts running in parallel wrote into each other's sinks.
- `RequestLogContext` (Core, scoped): the auth middleware fills it and the request logging reads it, because the request line is written after the auth module's log scope has closed.
- The request template uses `:l` on method and path (`HTTP {RequestMethod:l} {RequestPath:l} ...`); without it the rendered JSON quoted them.
- The email-in-logs tests (invitation, sign-in) are in the framework's `RequestContextTelemetryTests`: the sample has no invitation accept URL setting, so its invitation create returns 422.
- The bootstrap admin token handler is the only ASP.NET Core authentication scheme in the sample, so ASP.NET Core makes it the default and runs it on every request. Without a bearer token it now returns no result instead of failing, which removes an Information line and a setup state lookup per request. The Keycloak admin token cache logs its invalidation at Debug: options change notifications arrive several times per reload.

## 10. Tests

- **Unit:** `CorrelationContext` (begin and restore, nested, parallel tasks keep their own); `BackgroundRun` (new id each run, restored after); the event name of generic types; the query removal of a URI; the log template rule (§8); the layer and package rules (§2).
- **Framework integration** (GroundUp.Tests.Integration): a capturing `ILoggerProvider` with external scopes and an `ActivityListener`, in GroundUp.Tests.Common. A request's lines carry its correlation ID (the header it sent) and, signed in, its user, tenant and scope; two requests in two scopes log different `ScopeKey`; an event publish gives publish and handler spans under the request span, a failing handler an `Error` span; the sweeper's run has a correlation ID of its own.
- **Sample integration** (ProjectTracker.Tests.Integration, with Serilog): a capturing `ILogEventSink` registered in DI. A request gives one request line with the context; `GET /auth/callback?code=SECRET-CODE&state=x` leaves `SECRET-CODE` in no event and no span; creating an invitation and signing in leave no test email in any event; a request's span has Npgsql child spans.

## 11. Questions for Rob

| # | Question | Recommendation |
|---|---|---|
| Q1 | `BackgroundRun` opens a log scope, so GroundUp.Core needs `ILogger` (Microsoft.Extensions.Logging.Abstractions, Microsoft's interface package; no GroundUp dependency). Alternative: no log scope for background runs, only the correlation and the span, and Observability's enricher adds the correlation ID (then it reaches Serilog only). | Take the dependency: Core keeps zero GroundUp dependencies, and the context reaches any provider. |
| Q2 | Dashboard in `docker-compose.yml` (always up with Postgres) or in its own file. | `docker-compose.yml`: one less file, and the reset script needs no change. |

**Answers (Rob, 2026-12-18):** Q1 take the dependency; Q2 `docker-compose.yml`.

## 12. Gap analysis

Checked against the code after the design was approved.

| # | Finding | Handling |
|---|---|---|
| G1 | A service that takes `ICorrelationContext` must work without the API module (SDK use). | `CorrelationContext` is registered with `TryAddSingleton` by `AddGroundUpServices` as well as `AddGroundUpApi`; outside a request its value is null unless a background run began one. |
| G2 | No test factory sets an environment, so the test hosts run as Development and would load the sample's `appsettings.Development.json`: export to `localhost:4317` and write log files into the repo during tests. | The sample's test factories set `OTEL_EXPORTER_OTLP_ENDPOINT` and `GroundUp:Observability:LogFile` to empty in their configuration. A test checks no log file is written. |
| G3 | `GroundUpAuthWebApplicationFactory` removes the hosted services, so the sweeper and the seeder runner never run in the test host. | The integration test runs `DataSeederRunner.StartAsync` from the host's services (as `ProjectTrackerAuthFactory` already runs seeders); the sweeper's run is a unit test with a substitute repository. |
| G4 | An `ActivityListener` is process-wide and integration test classes run in parallel. | A test finds its request span by the `groundup.correlation_id` it sent, then the children by that span's trace ID. |
| G5 | Serilog writes the request line itself, so the scopes opened inside the pipeline do not reach it. | The diagnostic context and the correlation enricher add the fields (§7); the sample's test checks the request line's fields. |
| G6 | Log calls often put the template on the next line. | The template rule reads the call's text up to its closing `);`. |
| G7 | Applications may read `HttpContext.Items["CorrelationId"]` today. | The item stays (written by the middleware as now); GroundUp's own code reads `ICorrelationContext`. |

## 13. Pull requests

1. **Framework:** Core (context, background runs, names), the two middlewares, event spans, background runs, the email cleanup, the rule tests, framework unit and integration tests. About 25 files.
2. **Observability and the sample:** the package, its layer rules, the sample's wiring and configuration, the dashboard, the sample's integration tests, TESTING.md Part 15 (Sample data and Diagnostics become 16 and 17), ARCHITECTURE.md, README. About 15 files.
