# Requirements: Logging and telemetry (GU-123)

Structured logs and traces before the riskiest flow, the enterprise organizations (GU-69). Today the correlation ID reaches responses and error bodies but no log line, logs carry no tenant, user or scope, and nothing traces a request through the database and Keycloak. The order agreed on 2026-12-17 puts this story between the issues (GU-92) and GU-69.

Purpose (Rob): find any request by its correlation ID, see what it did and why, in development and in production, without the framework forcing a logging library on the applications that use it. The sample also lets an assistant read the logs of a run it did not start.

## Decisions (backlog review with Rob, 2026-12-18)

| # | Decision |
|---|---|
| D1 | **No `ILoggingService`.** Code logs through `ILogger<T>` (Microsoft.Extensions.Logging), which is the swappable layer: ASP.NET Core, EF Core and HttpClient log through it too. Serilog is the provider underneath, registered in one place, so replacing it is one change there. CLAUDE.md and the project rules say so. |
| D2 | **Serilog is the provider**, and only the new optional package `GroundUp.Observability` references it. The framework's other packages add their context in a provider-neutral way (logging scopes, `Activity` tags). |
| D3 | **`ICorrelationContext` in Core.** The correlation ID stays GroundUp's own (`X-Correlation-Id`), separate from the W3C trace ID; both are on every log line, and the correlation ID is a tag on the request's span, so each finds the other. |
| D4 | **Context per request:** every log line of a request carries its correlation ID, trace ID, span ID, tenant, user and scope. Context is per request, not per session, so two tabs in two scopes never mix. |
| D5 | **No personal data or secrets in logs:** user and tenant are ids; no email address, display name, token or authorization code. The statements that log email addresses change to ids. The invitation link stays logged in Development only, as today. |
| D6 | **No query strings** in request logs or spans, incoming or outgoing: the sign-in callback's `code` and `state`, Keycloak's `?email=` searches. Paths and routes only. |
| D7 | **Traces:** ASP.NET Core, HttpClient (Keycloak), the database (Npgsql's instrumentation; EF Core's is still prerelease), and GroundUp's own spans for event publishing, event handlers and background runs. |
| D8 | **Background runs** (the sign-in state cleanup, the seeders, the migrations at startup) get a span and a correlation ID of their own per run. |
| D9 | **Metrics:** the built-in ones only (ASP.NET Core, HttpClient, .NET runtime). GroundUp's own metrics wait for a story that needs one. |
| D10 | **Export over OTLP** when `OTEL_EXPORTER_OTLP_ENDPOINT` is set: traces, metrics and logs. Console logs always: readable in Development, compact JSON elsewhere. |
| D11 | **The sample in Development** sends everything to an **Aspire Dashboard** container (pinned) in its docker compose, and also writes JSON log lines to a rolling file in `apps/ProjectTracker/logs/` (git-ignored), so anyone (or an assistant) can search a run by correlation ID, whoever started the app. |
| D12 | **Levels:** GroundUp's code at Information; Microsoft's and EF Core's at Warning. One request log line replaces ASP.NET Core's several per request; `/health` is not logged. |

## Requirements

### Requirement 1: The correlation context

1. `ICorrelationContext` (GroundUp.Core) gives the current correlation ID to any layer: controllers, services, repositories, event handlers. It has no dependency on ASP.NET Core.
2. In a request it is the ID the correlation middleware chose (the valid incoming `X-Correlation-Id`, else a new one), the same value the response header and error bodies carry.
3. Outside a request, code can start a correlation of its own for a unit of work (a background run); it ends with that unit of work and does not leak to the next.
4. Two concurrent requests never see each other's correlation ID.

### Requirement 2: Context on every log line

1. Every log line written during a request carries `CorrelationId`, `TraceId` and `SpanId`; once the request is authenticated, also `TenantId`, `UserId` and `ScopeKey` (the scope the request runs in, `{levelKey}:{scopeId}`). A request without a user or tenant has none of those fields rather than empty ones.
2. The framework adds this context without referencing Serilog, so it reaches any logging provider that reads scopes.
3. An application without the auth module still gets the correlation and trace fields.
4. Log lines of a background run carry its correlation ID and trace fields.

### Requirement 3: No personal data or secrets

1. No framework log statement writes an email address, display name, password, token, authorization code or invitation or join-link token. The current statements that write email addresses are changed to ids. The development-only invitation link is the one exception.
2. Request logs and spans never include a query string, for incoming requests and for outgoing calls.
3. A test signs in through the callback and checks that the authorization code is in no captured log line or span, and that no captured line contains a test user's email address.

### Requirement 4: Traces

1. A request produces a span with the route, the method and the status code, tagged with `groundup.correlation_id` and, once known, `groundup.tenant_id`, `groundup.user_id` and `groundup.scope_key`.
2. Its database commands and its calls to Keycloak are child spans; database spans show the SQL text without parameter values.
3. Publishing an event and each handler that runs produce spans (source `GroundUp.Events`) named after the event type, children of the request's span; a failing handler marks its span as failed and is logged with the context.
4. Each background run produces a span (source `GroundUp.Background`) named after the work.

### Requirement 5: The `GroundUp.Observability` package

1. `AddGroundUpObservability(builder)` sets up Serilog from configuration, request logging, OpenTelemetry tracing and metrics as above, and OTLP export when the endpoint is configured. An application with its own setup does not call it, and the rest of GroundUp works the same.
2. Only this package references Serilog or the OpenTelemetry exporters; a test checks it.
3. Configuration follows the usual sections (`Serilog` for levels and sinks; the standard `OTEL_*` variables for export), so production applications choose their sinks (for example CloudWatch) without code.

### Requirement 6: The sample

1. Project Tracker calls `AddGroundUpObservability`; its logs carry the context of Requirement 2.
2. In Development: the Aspire Dashboard in the sample's docker compose (a pinned image, UI on a fixed local port), the API exporting logs, traces and metrics to it, and a rolling JSON log file in `apps/ProjectTracker/logs/` (git-ignored, a few days kept).
3. A request's trace in the dashboard shows the API, Postgres and Keycloak.
4. The reset and setup scripts and the README work with the new container.

### Requirement 7: Tests and documentation

1. Unit tests: the correlation context (per request, background runs, no leaking), the query-string rule.
2. Integration tests on the test host with captured log lines and spans: a request's lines carry its correlation ID, tenant, user and scope; two requests in two scopes log different scope keys; an event produces publish and handler spans; the secrets and emails of Requirement 3 appear nowhere; a background run has its own correlation ID.
3. TESTING.md Part 15 "Logs and traces" (with its Prerequisites block): find a request by the correlation ID shown in an error panel, in the dashboard and in the log file; follow its trace through Postgres and Keycloak; two tabs in two projects log different scopes. Sample data and Diagnostics become Parts 16 and 17.
4. ARCHITECTURE.md (observability), BUILD_PHASES.md, CLAUDE.md and the project rules (done in this branch).

## Not in this part

- GroundUp's own metrics (counters for sign-ins, permission refusals, events), dashboards and alerts.
- Audit (GU-39): who changed what is a separate record, not a log.
- Log retention and shipping in production beyond choosing a sink in configuration.
- Tracing the web app in the browser.
