# Tasks: Framework Cleanup (GU-115)

Requirements: [requirements.md](requirements.md). Design: [design.md](design.md). One task group at a time; build, test and commit after each, then stop for review.

## PR 115a: Neutral framework

- [x] 1. `RoleType.Custom` and neutral wording
  - [x] 1.1 `RoleType.Custom = 2`; `RoleService`, the roles API's comments, `CreateRoleDto`, the web's role type names and labels; tests (design §2)
  - [x] 1.2 Neutral wording in `src/` (comments, messages, `example.test`); the framework's own test levels and names (`team`, `test-realm`, `test-app`, `test-admin`)
  - [x] 1.3 Names from the application: `SetupOptions.Keycloak.AdminClientId` (validated at startup), no realm default, `GROUNDUP_DESIGN_CONNECTION`; the app's `appsettings` sets today's values (G2)
  - [x] 1.4 All suites; commit; PR info
  - _Requirements: 1_

## PR 115b: Project Tracker's place and names

- [x] 2. The move to `apps/ProjectTracker`
  - [x] 2.1 `git mv` to `apps/ProjectTracker/ProjectTracker.Api`, `.Web`, `.Tests.Integration`; commit (renames only)
  - [x] 2.2 Namespaces `ProjectTracker.*`, `ProjectTrackerDbContext`, `AddProjectTrackerDevTools`, project and assembly names, the solution, the web package name, the titles (design §3)
  - [x] 2.3 References: CLAUDE.md, ARCHITECTURE.md, BUILD_PHASES.md, the steering file, READMEs, `.vscode`, `.gitignore`, `scripts/`, `.env.example`, TESTING.md, the e2e README, the framework test projects' references
  - [x] 2.4 All suites, e2e included, from the new paths; commit; PR info
  - _Requirements: 2_

## PR 115c: The framework's test host

- [x] 3. The host, the settings admin endpoints, the shared factory
  - [x] 3.1 `tests/GroundUp.Tests.Host`: `Program` (namespaced), `HostDbContext`, its migration, `TestItem` stack, `Team` stack with `TeamService` (design §4.1)
  - [x] 3.2 The settings definitions, groups and levels controllers move into `GroundUp.Api`; the app's copies deleted (§4.2)
  - [x] 3.3 `src/GroundUp.Auth.Tests.Common` with `GroundUpAuthWebApplicationFactory` (§4.3, G1); `AuthFlowTestFixture` and the eight factories on the host
  - [x] 3.4 The framework's filtering, paging, soft delete, isolation and scope tests on `TestItem` and teams; all suites; commit (split into 115c-1 here if past about 30 files: PR info)
  - _Requirements: 3.1 to 3.4_

- [x] 4. The app's tests move; the rule
  - [x] 4.1 `ProjectTracker.Tests.Integration`: `ProjectTrackerApiFactory` on the shared factory; `SampleDataApiTests`, the workspace lifecycle tests, `DemoSettingsSeederTests`, the app's filtering checks (§4.4)
  - [x] 4.2 `ProjectTracker.Tests.Unit`: the validator and settings seeder tests
  - [x] 4.3 `LayerRulesTests`: no `GroundUp.*` assembly references `ProjectTracker.*` (§4.5); the framework test projects' references to the app removed
  - [x] 4.4 All suites; commit; PR info
  - _Requirements: 3.5, 3.6_

## PR 115d: Migrations and Project Tracker's environment

- [ ] 5. One migration per DbContext; the app's own environment
  - [ ] 5.1 Old migrations deleted; `Initial` for `ProjectTrackerDbContext`, `AuthDbContext` (startup: the host), `HostDbContext`; hand-written SQL in the old ones checked (schema kept in the model, data moves dropped) (§5)
  - [ ] 5.2 Data-move tests deleted; the constraint tests as `Auth/Schema/AuthSchemaTests.cs`
  - [ ] 5.3 The dev environment in `apps/ProjectTracker/` with its names (database, realm, clients, domains); `appsettings`, scripts, `vite.config.ts`, e2e defaults, `.env.example`, `DevSettingsSeeder` (§5, D8, G3, G7)
  - [ ] 5.4 TESTING.md (hosts file, Keycloak, reset once), the API guide's reset section, CLAUDE.md, ARCHITECTURE.md, the steering file, BUILD_PHASES.md (§6)
  - [ ] 5.5 `dev-reset`, `dev-setup`, a fresh start; all suites, e2e included; commit; PR info
  - _Requirements: 4, 5_

## After GU-115

- Jira: GU-115 Done; then GU-116.
