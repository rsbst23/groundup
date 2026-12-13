# Design: Framework Cleanup (GU-115)

## 1. Overview

Four PRs, in order. Each leaves every suite green.

| PR | What |
|---|---|
| 115a | `RoleType.Custom`; neutral wording in `src/` and in the framework's tests |
| 115b | `samples/` → `apps/ProjectTracker/`, names and namespaces `ProjectTracker.*` (a pure move) |
| 115c | `tests/GroundUp.Tests.Host`; the framework's fixtures on it; the app's tests moved to Project Tracker's projects |
| 115d | One initial migration per DbContext; data-move tests removed; reset documented |

## 2. `RoleType.Custom` and neutral wording (115a)

- `RoleType.Workspace = 2` becomes `RoleType.Custom = 2` with the summary "A role people created in their organization (a tenant, or a level below it)". Uses: `RoleService` (create accepts `Application` or `Custom`), the roles controller's comments, `CreateRoleDto`'s comment, unit and integration tests, the web's role type names (`api/types.ts`, the role pages' labels: "Custom").
- Wording: every comment or message in `src/` that uses "workspace" as its example says "a level below the tenant" or uses `team`. Found with `git grep -n -i workspace -- src` (about 30 files, comments only apart from `RoleType`).
- The framework's tests: where a test registers or names a level of its own (fakes, in-memory chains, unit tests of the scope services), it uses `team`. Tests that run on the sample's `Program` keep the sample's `workspace` level until 115c moves them.

## 3. Project Tracker's place and names (115b)

A pure move: no behaviour changes, so the diff is reviewable as renames.

| Before | After |
|---|---|
| `samples/GroundUp.Sample/GroundUp.Sample.csproj` | `apps/ProjectTracker/ProjectTracker.Api/ProjectTracker.Api.csproj` |
| `samples/GroundUp.Sample.Web/` (package `groundup-sample-web`) | `apps/ProjectTracker/ProjectTracker.Web/` (package `project-tracker-web`) |
| `samples/GroundUp.Sample.Tests.Integration/` | `apps/ProjectTracker/ProjectTracker.Tests.Integration/` |
| namespaces `GroundUp.Sample.*` | `ProjectTracker.Api.*`, `ProjectTracker.Tests.Integration.*` |
| `SampleDbContext` | `ProjectTrackerDbContext` |
| `AddSampleDevTools`, `SampleDevToolsServiceCollectionExtensions` | `AddProjectTrackerDevTools`, `ProjectTrackerDevToolsServiceCollectionExtensions` |
| solution folder `samples` | `apps` |

- `git mv` for every file, then the text changes, in two commits, so git keeps the history.
- Titles: the web app's `<title>` and top bar "Project Tracker"; Swagger's document title.
- References updated: `groundup.sln`, CLAUDE.md, ARCHITECTURE.md, BUILD_PHASES.md, `.kiro/steering/groundup-rules.md` (its project table), README files, `.vscode/launch.json` and `tasks.json`, `.gitignore`, `scripts/dev-reset.ps1` and `dev-setup.ps1`, the web's `.env.example`, TESTING.md, the e2e README, the framework test projects' `ProjectReference`s (until 115c removes them).
- Unchanged on purpose: the database name (`groundup`), the Keycloak realm and clients, the dev ports, and the `X-GroundUp-*` headers: they belong to the dev environment and the framework, not to the app's name.
- Migrations are not regenerated here (115d); their namespaces follow the move.

## 4. The framework's test host (115c)

### 4.1 The project

`tests/GroundUp.Tests.Host` (`Microsoft.NET.Sdk.Web`, `IsPackable=false`), referencing the framework projects only.

```
GroundUp.Tests.Host/
  Program.cs                 every framework module, as an application registers them
  Data/HostDbContext.cs      GroundUpDbContext + TestItem + Team
  Data/Migrations/           its own (one initial migration after 115d)
  TestItems/                 TestItem, TestItemKind, TestItemDto, mapper, repository, service, validator, controller
  Teams/                     Team, TeamDto, mapper, repository, TeamScopeHierarchy, TeamService, controller
```

- `Program.cs` mirrors the app's registrations: Postgres (`HostDbContext`), events, services (its assembly), API, scopes with `AddLevel("team", "Team", Tenant, inheritsRoles: false)` and `TeamScopeHierarchy`, settings, bootstrap, setup, auth Postgres, auth, auth API, Keycloak, health checks; the pipeline `UseGroundUpSecurityHeaders`, `UseGroundUpMiddleware`, `UseGroundUpAuth`, controllers, `/health`. No Swagger, no dev tools.
- **`TestItem`** (`ITenantEntity`, `IAuditable`, `ISoftDeletable`): `Name` (string), `Code` (string, nullable), `Count` (int), `BigNumber` (long), `Amount` (decimal), `Weight` (double), `IsActive` (bool), `Kind` (enum `TestItemKind`: Low, Normal, High, Critical), `OccurredAt` (DateTime), `DueOn` (DateOnly, nullable), `Discount` (int, nullable), `OwnerId` (Guid, nullable). The filtering, sorting and paging tests that use the app's `Order` move to it, keeping their cases.
- **`Team`** (`ITenantEntity`, `IAuditable`): `Name`, `Description`; `TeamService` creates and deletes through `IScopeLifecycleService` exactly as the app's workspace service does; `/api/teams`. The scope tests that used workspaces (lifecycle, hierarchy, settings below a tenant, scope per request) use teams.

### 4.2 The settings admin endpoints move into the framework

The definitions, groups and levels controllers (`/api/settings/definitions`, `/groups`, `/levels`) are in the app, but six framework test files test them and every application needs them: they become framework controllers in `GroundUp.Api` (next to `SettingsController`), thin over `ISettingsAdminService` as today. The app's copies are deleted. Authorization is unchanged (System Admin to change, `settings.read` to list).

### 4.3 Fixtures

- **`GroundUpAuthWebApplicationFactory<TProgram, TContext>`** in `GroundUp.Tests.Common` (the package consuming applications use for their tests): the part of today's `AuthFlowTestFixture` that any application needs: one Postgres container, both DbContexts migrated before the host starts, the identity provider mocks, the test signing key and settings, `GenerateTestToken`, the seed hook, running the scope level and level Admin seeders.
- `AuthFlowTestFixture` derives from it with the host's `Program` and `HostDbContext`, keeping its test-only extras (invitation capture, the domain and accept URL settings).
- The eight `GroundUpWebApplicationFactory<Program, SampleDbContext>` factories become `<Program, HostDbContext>` of the host. The host's `Program` is `GroundUp.Tests.Host.Program` (a namespace, so it never clashes with an application's top-level `Program`).

### 4.4 Tests that move to Project Tracker

| Test | To |
|---|---|
| `SampleDataApiTests`, the workspace lifecycle tests, `DemoSettingsSeederTests`, the app's own filtering tests (`OrderFilteringTests` cases that check the app's mapping) | `ProjectTracker.Tests.Integration`, on a `ProjectTrackerApiFactory : GroundUpAuthWebApplicationFactory<Program, ProjectTrackerDbContext>` |
| `SampleValidatorsTests`, `DefaultSettingsSeederTests` | the new `ProjectTracker.Tests.Unit` (xUnit, NSubstitute, FluentAssertions) |

The framework's copies of the filtering cases run on `TestItem` (4.1); the app keeps only what checks the app.

### 4.5 The rule, enforced

`LayerRulesTests` gains: no assembly named `GroundUp.*` (production or test) references an assembly named `ProjectTracker.*`. The test projects are checked by loading `GroundUp.Tests.Unit` and `GroundUp.Tests.Integration`'s references.

## 5. Squashed migrations (115d)

- Delete `apps/ProjectTracker/ProjectTracker.Api/Data/Migrations/*`, `src/GroundUp.Auth.Data.Postgres/Migrations/*` and the host's; then `dotnet ef migrations add Initial` for each: `ProjectTrackerDbContext` (startup: ProjectTracker.Api), `AuthDbContext` (startup: the host, so the framework's migration does not depend on the app), `HostDbContext` (startup: the host).
- Hand-written SQL in old migrations is checked: anything that is schema (case-insensitive unique indexes, check constraints) must be in the model configuration, so the new initial migration contains it; anything that moved data goes.
- Tests: the `Up_` and `Down_` tests of `PendingMembersMigrationTests`, `PolicyIndexMigrationTests`, `RoleIndexMigrationTests`, `ScopedAccessMigrationTests` and the whole of `SettingsMigrationTests` are deleted; their `After_` tests and `LevelAdminSeeder_TwiceOnPostgres` become `Auth/Schema/AuthSchemaTests.cs`, run on a database migrated with the new initial migration.
- `scripts/dev-reset.ps1` and TESTING.md: "after GU-115, reset once"; the troubleshooting rows about the old migrations (ScopedAccess) go; the API guide's reset section says the same.

## 6. Docs

- CLAUDE.md and the steering file: the layout (`src/` framework, `tests/` its tests and host, `apps/ProjectTracker/` the application), the project table (ProjectTracker.Api, .Web, .Tests.Unit, .Tests.Integration; GroundUp.Tests.Host), the rule "the framework knows no application concept; its tests run on GroundUp.Tests.Host".
- ARCHITECTURE.md: the same layout, `GroundUpAuthWebApplicationFactory` for applications' tests, the settings admin endpoints in `GroundUp.Api`.
- BUILD_PHASES.md: GU-115 in Phase 10p.

## 7. Tests

- 115a: the existing suites, renamed; a test that `RoleType.Custom` is 2.
- 115b: every suite from the new paths, e2e included.
- 115c: every framework test on the host; Project Tracker's tests in its projects; the reference rule (4.5).
- 115d: a fresh environment comes up; the schema tests; every suite.

## 8. Notes for review

- **Settings admin controllers move into `GroundUp.Api`** (4.2): a framework change outside the requirements' wording, needed because framework tests depend on them and every app would copy them.
- **`GroundUpAuthWebApplicationFactory` in `GroundUp.Tests.Common`** (4.3): the auth-enabled factory becomes reusable by applications, so Project Tracker's tests and the framework's share it instead of copying 400 lines.
- **Infrastructure names unchanged** (3): database, realm, clients, ports; renaming them is churn with no benefit now.
- **115c is the large PR**: if it passes about 30 files it splits into 115c-1 (the host, the settings admin controllers, the shared factory, the fixtures on the host) and 115c-2 (the tests moved, the reference rule).
