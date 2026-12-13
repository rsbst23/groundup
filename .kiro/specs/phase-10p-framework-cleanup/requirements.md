# Requirements: Framework Cleanup (GU-115)

## Context

First story of Project Tracker (GU-114, brief `.kiro/specs/jira-light/brief.md`, gap G1). The framework must not know an application's levels or entities, and the sample is becoming a product. Nothing has been deployed, so old migrations can go.

What exists (checked against main after GU-114's brief):
- **`RoleType.Workspace`** (value 2, `GroundUp.Auth.Core`): "a user-created role within a tenant". It has nothing to do with the sample's Workspace level; the name conflates the two. Used by `RoleService` (create accepts Application or Workspace), the roles API and the web's role pages.
- **"workspace" in the framework**: doc comments and examples in `GroundUp.Auth.Api`, `GroundUp.Auth.Core`, `GroundUp.Auth.Services`, `GroundUp.Core`, `GroundUp.Services` (about 30 files), and in the framework's tests (about 50 files).
- **The sample**: `samples/GroundUp.Sample` (API, 85 files in `GroundUp.Sample.*` namespaces), `samples/GroundUp.Sample.Web` (web app, TESTING.md, e2e), `samples/GroundUp.Sample.Tests.Integration`. Named in `groundup.sln`, CLAUDE.md, ARCHITECTURE.md, BUILD_PHASES.md, the steering file `groundup-rules.md`, `.vscode`, `.gitignore`, `scripts/dev-reset.ps1`, the web's README, `.env.example` and e2e README. No CI workflows exist yet.
- **The framework's integration tests run on the sample**: `AuthFlowTestFixture` (49 test files) is a `WebApplicationFactory` of the sample's `Program`; eight other factories (settings, setup wizard, bootstrap mode, first admin, health checks, body size, rate limits, the sample API) are `GroundUpWebApplicationFactory<Program, SampleDbContext>`. Tests use the sample's `Order` and `Customer` (filtering, paging), its `Workspace` (scope lifecycle), its seeders and its DbContext. The framework's tables (settings, scope levels, bootstrap state) are configured into the application's DbContext, so a host needs a DbContext of its own.
- **The unit tests reference the sample**: `SampleValidatorsTests`, `DefaultSettingsSeederTests`.
- **Migrations**: the sample's DbContext has 12, the auth DbContext 10. Migration tests: `PendingMembersMigrationTests`, `PolicyIndexMigrationTests`, `RoleIndexMigrationTests`, `ScopedAccessMigrationTests` (auth), `SettingsMigrationTests` (sample). Their `Up_` and `Down_` tests check old data moves; their `After_` tests check constraints the schema still has (unique names ignoring case, restricted deletes, one membership per user and scope) and the level Admin seeder on Postgres.

## Decisions (with Rob)

| # | Decision |
|---|---|
| D1 | `RoleType.Workspace` becomes **`RoleType.Custom`**, value 2 kept. |
| D2 | No application concept in the framework: neutral wording ("a level below the tenant") in code, comments and tests; neutral test levels. |
| D3 | The app moves to **`apps/ProjectTracker/`**: `ProjectTracker.Api` (was `GroundUp.Sample`), `ProjectTracker.Web` (was `GroundUp.Sample.Web`), `ProjectTracker.Tests.Integration` (was `GroundUp.Sample.Tests.Integration`), a new `ProjectTracker.Tests.Unit`; namespaces `ProjectTracker.*`. |
| D4 | The framework's integration tests run on **`tests/GroundUp.Tests.Host`**, a minimal ASP.NET Core app used only by tests (never packed): every framework module, a neutral level **`team`** under Tenant (roles not inherited), a test entity **`TestItem`** (tenant-scoped, audited, soft-deletable, every data type) with CRUD endpoints, a small `TeamService` that creates and deletes teams through the scope lifecycle. |
| D5 | Tests of the app's own code move to Project Tracker's test projects; neither framework test project references the app afterwards. |
| D6 | Migrations are squashed last: one initial migration per DbContext (Project Tracker, auth, the test host). Data-move tests go; constraint tests stay, against the squashed schema. Environments are reset. |
| D8 | **Names chosen by the application, never by the framework**: the database, the Keycloak realm and clients, the dev domains. The framework requires them and reads them from the application's configuration or the setup wizard; framework-owned keys (the `groundup.setup` settings group, cache keys, `X-GroundUp-*` headers) stay. Project Tracker's dev environment moves into `apps/ProjectTracker/` with its own names: database `project_tracker`, realm `project-tracker`, clients `project-tracker-app` and `project-tracker-admin`, domains `*.projecttracker.test`. |
| D7 | PRs: **115a** `RoleType.Custom` and neutral wording; **115b** the rename and move to `apps/ProjectTracker`; **115c** the test host and the tests moved; **115d** the migrations. |

## Requirements

### Requirement 1: `RoleType.Custom` and neutral wording (115a)

1. `RoleType.Workspace` is renamed `RoleType.Custom` ("a role people created in their organization"), value 2; `RoleService`, the roles API's documentation, the web's role pages and every test use the new name. The API's JSON keeps sending the number.
2. No file under `src/` mentions "workspace" or "project" as an application concept; examples say "a level below the tenant" or use a neutral example (`team`).
3. Framework tests that name a level for their own setup use neutral names (`team`); tests of the app move in 115c.
4. The setup wizard's Keycloak admin client id comes from the application's configuration (`GroundUp:Setup:Keycloak:AdminClientId`), no default; startup fails with a message naming the key when it is missing.
5. The realm name setting has no default value; the wizard asks for it.
6. `AuthDbContextDesignTimeFactory` reads its connection string from `GROUNDUP_DESIGN_CONNECTION` and stops with a message when it is not set.
7. Framework messages and tests use neutral names (`example.test`, `test-realm`, `test-app`, `test-admin`).

### Requirement 2: Project Tracker's place and names (115b)

1. `samples/` becomes `apps/ProjectTracker/` with `ProjectTracker.Api`, `ProjectTracker.Web`, `ProjectTracker.Tests.Integration`; namespaces, assembly names and the solution follow; the web app's package name becomes `project-tracker-web`.
2. Every reference follows: `groundup.sln`, CLAUDE.md, ARCHITECTURE.md, BUILD_PHASES.md, the steering file's project table, README files, `.vscode`, `.gitignore`, `scripts/`, `.env.example`, TESTING.md, the e2e README, and the framework test projects' references (until 115c removes them).
3. The app's titles say Project Tracker (the web app's title and top bar, Swagger's title); its behaviour is unchanged.
4. Every suite passes, e2e included, from the new paths.

### Requirement 3: The framework's own test host (115c)

The auth-enabled test factory is a new package `src/GroundUp.Auth.Tests.Common` (references `GroundUp.Tests.Common` and the auth projects), so `GroundUp.Tests.Common` stays free of the optional auth module.

1. `tests/GroundUp.Tests.Host`: a web app with a `Program` that registers every framework module as an application would (API, Postgres, events, services, scopes with the level `team`, settings, bootstrap, setup, auth, auth API, Keycloak), a `HostDbContext` with the framework's configurations and `TestItem`, and its migrations.
2. `TestItem`: tenant-scoped, audited, soft-deletable, with a property of each type the filters handle (string, int, long, decimal, double, bool, enum, `DateTime`, `DateOnly`, nullable variants, a Guid reference); repository, service, controller (`/api/test-items`), validator.
3. `Team` (level `team` under Tenant, roles not inherited) with a `TeamService` and `/api/teams` that create and delete through `IScopeLifecycleService`, as the app's workspaces do.
4. `AuthFlowTestFixture` and the eight other factories use the host; the filtering, paging, soft delete and tenant isolation tests use `TestItem`; the scope lifecycle tests use teams.
5. Tests of the app's own code move: `SampleDataApiTests`, the workspace lifecycle tests, `DemoSettingsSeederTests`, the app's filtering tests to `ProjectTracker.Tests.Integration` (with an auth-enabled fixture of its own); `SampleValidatorsTests`, `DefaultSettingsSeederTests` to the new `ProjectTracker.Tests.Unit`.
6. `GroundUp.Tests.Unit` and `GroundUp.Tests.Integration` no longer reference `ProjectTracker.*`; a test fails if one does (in `LayerRulesTests` or beside it).

### Requirement 4: Squashed migrations and Project Tracker's environment (115d)

1. One initial migration per DbContext: Project Tracker's, auth's, the host's; the old ones deleted.
2. Data-move tests deleted (`Up_` and `Down_` tests of the four auth migration test classes, `SettingsMigrationTests`); the constraint tests (`After_` and the level Admin seeder) kept as schema tests of the squashed migration.
3. `scripts/dev-reset.ps1`, TESTING.md and the API guide say that an existing environment must be reset once; the troubleshooting entries about old migrations go.
4. `docker-compose.yml`, `docker-compose.keycloak.yml` and `keycloak/realm.json` move to `apps/ProjectTracker/` with the names of D8; the app's `appsettings`, the scripts, the web's dev server hosts, the e2e defaults and TESTING.md (hosts file, sign-in steps) follow.
5. A fresh environment comes up (`dev-reset`, `dev-setup`, the API's startup migration) and every suite passes.

### Requirement 5: Docs

1. CLAUDE.md, ARCHITECTURE.md and the steering file describe the layout: the framework (`src/`), its tests and test host (`tests/`), the application Project Tracker (`apps/ProjectTracker/`), and the rule that the framework knows no application concept.
2. BUILD_PHASES.md: GU-115 in Phase 10p.
