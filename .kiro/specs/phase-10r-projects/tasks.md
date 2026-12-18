# Tasks: Projects (GU-113)
Requirements and design are approved (design section 11 is the gap analysis). One numbered task at a time: build, run the tests, commit, stop for review. PR boundaries are marked; each PR gets its own branch from main after the one before is merged (`phase-10/gu-113-rename`, `phase-10/gu-113-create`, `phase-10/gu-113-settings`). The spec is on `phase-10/gu-113-spec`.

Conventions for every task: file-scoped namespaces, XML docs on public types, `sealed` where it fits, NSubstitute for mocks, test names `Method_Scenario_Result`. Dev resets (`.\scripts\dev-reset.ps1 -Force`, start the API, `.\scripts\dev-setup.ps1`) are approved in tasks 1 and 4. Decision recorded: the built-in roles live at System, supplied through `IBuiltInRoleProvider` (framework seam, app data).

## PR 1: the rename (113a, no new behavior)
- [x] 1. Workspace becomes Project in the app
  - [x] 1.1 API: entity, DTO, keys, mapper, repository, service, validator, scope hierarchy, controller (`/api/projects`), `Program.cs` registration, level key `project`, `ProjectTrackerErrorCodes`; comments and XML docs
  - [x] 1.2 The new migration (drops `Workspaces`, creates `Projects`); the model snapshot
  - [x] 1.3 App unit and integration tests renamed and green (`WorkspaceKeysTests`, `WorkspaceKeyApiTests`, tenant isolation, swagger, validators)
  - [x] 1.4 Web: `api/projects.ts`, `ProjectDto`, `PROJECT_LEVEL`, shell, roles, members, settings code and their unit tests; no `orkspace` left in `src/`
  - [x] 1.5 e2e specs and helpers (`createProject`), `scripts/` and dev seed data (G9); TESTING.md Parts 7 to 11 and the framework comments that name the sample's level; ARCHITECTURE.md wording
  - [x] 1.6 Dev reset, start the API and the web app, run all suites and e2e
  - [x] 1.7 `grep -ri workspace` over `apps/`, `scripts/`, `*.md` (outside history entries): empty
- [x] 2. The default role box at organization level only
  - [x] 2.1 `showsDefaultRole(levelKey)` and its use in `RolesPage`
  - [x] 2.2 Web unit test; TESTING.md step for it (Part 6: the box at the organization, not at a project)
  - **Stop: Rob reviews PR 1 (mechanical; the grep and the green suites are the evidence). Open the PR.**

## PR 2: keys, built-in roles, create and list (113b)
- [x] 3. The built-in role seam (framework)
  - [x] 3.1 `BuiltInRoleDefinition`, `IBuiltInRoleProvider`, `BuiltInRoleScanner` and `AddBuiltInRoles<T>()` (GroundUp.Auth.Core and Services)
  - [x] 3.2 `BuiltInRoleSeeder` (order 30): finds or creates the role and its policy owned at System, sets the policy's permissions to the listed keys, never deletes; an unknown key or level fails startup naming it
  - [x] 3.3 Unit tests (new, update, idempotent, unknown key, unknown level, never deletes); a provider in `GroundUp.Tests.Host`; an integration test that the roles exist, are visible in an organization as inherited, and can be an implicit role
  - [x] 3.4 ARCHITECTURE.md: the section on built-in roles
- [x] 4. Project permission keys and roles
  - [x] 4.1 `ProjectTrackerPermissionDefinitions` (four keys, texts, `requires`); registration; `PermissionKeys` in the web; `WebPermissionKeysTests`
  - [x] 4.2 `ProjectTrackerBuiltInRoles` (Project Viewer, Project Member); registration
  - [x] 4.3 Tests: definitions follow the convention; the roles seed at startup in the app's integration host
  - [x] 4.4 Dev reset
- [x] 5. Authorization and the list in `ProjectService`
  - [x] 5.1 `CanAtProjectAsync` (key at the project, or `auth.scopes.delegate` at the organization); create needs `projects.projects.create` at the organization
  - [x] 5.2 `GET /api/projects` (openable, paged, searched by name or key, sorted by name); `GET /api/projects/{id}` with `404` for not found or not allowed
  - [x] 5.3 `ProjectDto.AccessLevel` (stored, default Private; applied in PR 3), `PROJECT_NAME_TAKEN` and `PROJECT_KEY_TAKEN` with the field in `errors`; unique `(TenantId, Name)` index and the case-insensitive check
  - [x] 5.4 Unit tests (order of steps, undo) and integration tests (Tenant Admin, member without the key, custom role at the organization, the list for Private/Limited/Open as set directly, tenant isolation)
- [x] 6. Create dialog, first screen, Projects page, sidebar
  - [x] 6.1 `NewProjectForm` as a dialog: name, key (suggested), description, access level (read-only until PR 3 wires it; Private); disabled with the reason without the key
  - [x] 6.2 First screen: "Create your first project" or "No projects yet"
  - [x] 6.3 Projects page on `GET /api/projects`; sidebar recent projects (`recentProjects.ts`), the first five when there are none, View all; the shared query key family invalidated by create
  - [x] 6.4 Web unit tests (`recentProjects`, gating helpers)
  - [x] 6.5 e2e `projects.spec.ts` part 1 (first project, create from the sidebar, a member cannot create); TESTING.md Part 13 steps 13.1 to 13.3
  - [x] 6.6 All suites and e2e green
  - **Stop: Rob reviews PR 2 and walks 13.1 to 13.3. Open the PR.**

## PR 3: access level, keys, settings and delete (113c)
- [x] 7. Access level
  - [x] 7.1 `ProjectService`: apply the level as the implicit role on create and update (Private clears, Limited Project Viewer, Open Project Member), restore the column when the framework refuses (G4)
  - [x] 7.2 Integration tests: Limited and Open for a member with no row, Private `404`, a change on the next request, delete clears the implicit role, a custom role without `auth.roles.assign` is refused and the level stays
  - [x] 7.3 The dialog's access level control and `projectAccessText.ts` (what each level gives) with a unit test
- [x] 8. Key change with aliases
  - [x] 8.1 `ProjectKey` entity and migration; backfill is not needed (dev reset); the first key row on create
  - [x] 8.2 `ProjectScopeHierarchy.FindByKeyAsync` over `ProjectKeys`; `PUT` changes the key, keeps the old one, evicts the scope chain (G1); `KEY_CANNOT_CHANGE` removed
  - [x] 8.3 Tests: an old address resolves to the same project, an old key cannot be taken by another project, the same project can take it back, the unique index guards a race, the header shows the new key at once
  - [x] 8.4 Web: an address with an old key replaces itself with the current one (a test over the resolver)
- [x] 9. Project header menu and settings page
  - [x] 9.1 Header actions menu; the `/projects/{key}/admin/project` page: Details, Access (enabled by G4's rule), People (link), Delete with the typed key
  - [x] 9.2 Delete: the integration test that members, roles, implicit role, key rows and setting values go; the web lands on Projects
  - [x] 9.3 Web unit tests; e2e `projects.spec.ts` part 2 (access levels with a second person, key change and the old address, delete); TESTING.md Part 13 complete with Parts 6 to 11 checked for renamed steps
  - [x] 9.4 All suites and e2e green; BUILD_PHASES.md entry; Jira comments
  - **Stop: Rob walks Part 13. Open the PR.**

## Walkthrough (Rob, with the Claude Chrome extension, 2026-12-16, fresh reset and setup)
Part 13 against the branch of PR 3: 13.1 pass; 13.2 pass (one small issue: the name error stayed after the name changed); 13.3 pass; 13.4 pass; 13.5 pass; 13.6 steps 1 and 2 pass, step 3 (a person with projects.projects.update but not uth.roles.assign) not run; 13.7 pass except one bug. Bugs found and fixed in the walkthrough PR (phase-10/gu-113-walkthrough-fixes):
- **A:** after deleting a project and creating one with the same key, the app showed the deleted project (the address answer for the key was kept, and the recent list in the browser held the old name). Fixed: the kept answers are cleared after a create, a delete and a key change.
- **B:** the sidebar listed a project twice after its key changed, for people who had opened it under the old key. Fixed: recent projects are kept by project id, show the name and key the server says now, and a project that is gone or closed is dropped.
- **C:** the dialog's name error stayed after the name changed. Fixed (the Details form too).
Other differences found in Parts 1 to 3 (recorded in their task files): D Recent and Starred named no story; E Diagnostics without an organization says PERMISSION_REQUIRED (manual corrected); F the organization picker marked an organization current without one; G the Session page said the user belongs to no organization while loading; H Switch takes you to For you (manual corrected). Everything is in the walkthrough PR with new unit tests and e2e checks.

## After the last merge
- [x] 10. Switch to main and pull; GU-113 to Done with a comment (transition id "41"); tick this list; delete merged branches; next story GU-92.
