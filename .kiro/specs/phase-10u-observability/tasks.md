# Tasks: Logging and telemetry (GU-123)

Requirements and design approved (2026-12-18). One numbered task at a time, then stop for Rob's review.

## PR 1: the framework

- [ ] 1. The correlation context
  - [ ] 1.1 GroundUp.Core: `ICorrelationContext`, `CorrelationContext` (async-local, `Begin` restores), `GroundUpTelemetry` (source, tag and property names), `BackgroundRun.Start`; the Microsoft.Extensions.Logging.Abstractions reference (Q1)
  - [ ] 1.2 Registered by `AddGroundUpApi` and `AddGroundUpServices` (G1); `CorrelationIdMiddleware` begins the context, opens the `CorrelationId` log scope and tags the request span; `ExceptionHandlingMiddleware` and `SetupController` read `ICorrelationContext` (the item stays, G7)
  - [ ] 1.3 Unit tests: begin and restore, nesting, parallel tasks, the middleware's scope and tag
- [ ] 2. Request context, event spans, background runs
  - [ ] 2.1 `RequestScopeResolutionMiddleware`: one scope with `UserId`, `TenantId`, `ScopeKey` (header, else the token's default scope, else `tenant:{id}`; unknown fields left out) on every path, and the same tags on the request span
  - [ ] 2.2 `InProcessEventBus`: `publish` and `handle` spans, readable generic event names, failed handlers marked
  - [ ] 2.3 `BackgroundRun` around each sweep, the seeding (a child span per seeder) and the startup migration
  - [ ] 2.4 GroundUp.Tests.Common: a capturing `ILoggerProvider` (with scopes) and an activity capture (by correlation ID, G4)
  - [ ] 2.5 Tests: unit (event names, the sweeper's run, G3) and integration (a request's context, signed out and in; two scopes give two scope keys; event spans under the request; a failing handler; the seeder run's own correlation ID)
- [ ] 3. No personal data
  - [ ] 3.1 The statements that log email addresses log ids (design §8), the sample's `DevMailboxInvitationEmailSender` too
  - [ ] 3.2 The log template rule test (G6) with its one allow-listed exception
  - [ ] 3.3 All suites green
  - **Stop: Rob reviews PR 1. Open the PR.**

## PR 2: the package and the sample

- [ ] 4. `GroundUp.Observability`
  - [ ] 4.1 The project, `AddGroundUpObservability` (Serilog defaults, enrichers, console, file, OTLP; OpenTelemetry tracing and metrics, OTLP), `UseGroundUpRequestLogging`, the query removal
  - [ ] 4.2 `LayerRulesTests`: the Observability layer, and Serilog and the exporters referenced only there
  - [ ] 4.3 Unit tests: the query removal, the request line's level for health checks, the options
- [ ] 5. The sample
  - [ ] 5.1 `Program.cs`, the appsettings (the `Logging` sections go; Development: OTLP endpoint and log file), `.gitignore` for `apps/ProjectTracker/logs/`
  - [ ] 5.2 `docker-compose.yml`: the Aspire Dashboard (pinned, 127.0.0.1:18888 and :4317); the reset script's text
  - [ ] 5.3 The test factories override the endpoint and the log file (G2); integration tests: the request line with its context, `?code=SECRET-CODE` in no event or span, no test email after an invitation and a sign-in, Npgsql spans under a request, no log file written
  - [ ] 5.4 Dev reset; by hand: a request's trace in the dashboard shows the API, Postgres and Keycloak; the log file has its lines
- [ ] 6. Walkthrough material
  - [ ] 6.1 TESTING.md Part 15 "Logs and traces" with its Prerequisites (Sample data and Diagnostics become 16 and 17; the state table and Before You Start name the dashboard)
  - [ ] 6.2 ARCHITECTURE.md (observability), the sample's README; Jira comment on GU-123
  - [ ] 6.3 All suites and e2e green
  - **Stop: Rob walks Part 15. Open the PR.**

## After the last merge

- [ ] 7. Switch to main and pull; GU-123 Done; tick this list; delete merged branches; next: GU-69 (enterprise organizations), part 1.
