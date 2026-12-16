# Design: Projects (GU-113)

Requirements: `requirements.md` (approved). Everything here lives in Project Tracker (`apps/ProjectTracker`) except one small, generic framework addition (section 3, needs a decision). Names: the web app says "Project"; the code now says it too.

## 1. What exists

- The sample's `Workspace` entity, `WorkspaceService`, `WorkspacesController` (`/api/workspaces`), `WorkspaceScopeHierarchy` (level key `workspace`, registered as "Project"), `WorkspaceKeys` (key rules and suggestion), table `Workspaces` with a unique `(TenantId, Key)` index. A workspace's key cannot change (`KEY_CANNOT_CHANGE`).
- `WorkspaceService.AddAsync` already follows the framework's scope lifecycle (`CanCreateUnderAsync`, save, `OnScopeCreatedAsync`, undo on failure); delete calls `OnScopeDeletedAsync` and deletes the setting values. No permission key guards any of it.
- The framework: the level's built-in Admin ("Project Admin", seeded by `LevelAdminSeeder` from the level's name), implicit roles (`IScopeAccessService`, `/api/scopes/{levelKey}/{scopeId}/implicit-role`), the children list limited to what a person may open, address resolution by key (`IScopeHierarchy.FindByKeyAsync`), permission definitions (GU-118).
- The web app: `api/workspaces.ts`, `NewProjectForm`, `ProjectsPage`, `ProjectHeader`, `Sidebar` (lists up to 20 openable projects with a search), the address helpers (`PROJECT_LEVEL = 'workspace'`).

## 2. The rename (113a)

One pass, no compatibility layer (D1). The names that change:

| Was | Becomes |
|---|---|
| `Workspace`, `WorkspaceDto`, `WorkspaceKeys`, `WorkspaceMapper`, `WorkspaceRepository`, `WorkspaceService`, `WorkspaceDtoValidator`, `WorkspaceScopeHierarchy` | `Project...`, in `Entities`, `Dtos`, and so on |
| `/api/workspaces` | `/api/projects` (`ProjectsController`) |
| level key `workspace` | `project` (`ProjectScopeHierarchy.Key`); the web's `PROJECT_LEVEL`, `WORKSPACE_LEVEL` become one constant |
| built-in role "Workspace Admin" | "Project Admin" (the seeder renames it from the level's name) |
| web `api/workspaces.ts`, `createWorkspace`, `suggestWorkspaceKey` | `api/projects.ts`, `createProject`, `suggestProjectKey` |

**Database.** EF cannot see a rename, so the new migration drops `Workspaces` and creates `Projects` (and `ProjectKeys`, section 4). That is fine because nothing is deployed and the dev database is reset (`dev-reset.ps1`, `dev-setup.ps1`). The old migrations stay as history. The auth tables hold `workspace` as a level row and scope ids; the reset clears them.

**Elsewhere.** Tests (unit, integration, web, e2e), TESTING.md (Parts 7 to 11 say "workspace" in places: `Case A` and `Case B` become projects, the steps keep their meaning), the e2e helpers (`createWorkspace`), ARCHITECTURE.md's "the sample's Workspace" wording and the framework's own comments that name the sample's level. A grep for `orkspace` over `apps/` and the docs is the last step of 113a; only history entries (BUILD_PHASES.md, closed specs) may keep the word.

**The default role box (D10).** `RolesPage` shows `DefaultRoleBox` only when `scope.levelKey` is the tenant level. A web unit test covers the rule (a pure function `showsDefaultRole(levelKey)`).

## 3. Roles Viewer and Member (D2)

**What they are.** Two roles, assignable at the project level, each with one policy:

| Role | Policy | Permissions |
|---|---|---|
| Project Viewer | Project Viewer | `projects.projects.read` |
| Project Member | Project Member | `projects.projects.read` (issue write keys join it with the issues story) |

"Administrator" is the level's built-in Admin, named **Project Admin** (it passes every check at its scope; no policy).

**Decision for Rob: where they live.** D2 said "seeded once per organization". The framework offers a simpler and safer place: **owned at System**, which makes them visible in every organization and project. Then:

- Nothing has to run when an organization is created, and existing organizations need nothing at the next start.
- They are read-only in the web console ("defined above"), like the built-in Admins, so nobody edits the meaning of Viewer and Member for everyone. Organizations add their own roles for anything else.
- Their permissions are kept in step with the code: the seeder sets the policy to exactly the listed keys at each start.

Seeding needs to write a role and a policy owned at System. The auth module is the only code that should touch its tables, so the design adds one small generic seam to GroundUp, the same shape as GU-118's permission definitions:

- `IBuiltInRoleProvider` (GroundUp.Auth.Core): an application returns `BuiltInRoleDefinition(Name, Description, AssignableLevelKey, PermissionKeys)` records. The records carry no Project Tracker idea; "Project Viewer" is data the app supplies.
- `BuiltInRoleSeeder` (GroundUp.Auth.Data.Postgres, order after the permission seeder): for each definition, finds or creates the role and its policy (owned at System, named by the definition, flagged so the console shows them as code-defined), sets the policy's permissions to the listed keys, never deletes. A key that is not in the catalogue is a startup error, as for `requires` in GU-118. Registration: `AddBuiltInRoles<T>()`.
- The roles are `IsBuiltIn = false`: they are ordinary roles and can be held, set as an implicit role, and attached policies show in explanations. They are protected from edits by being owned at System (inherited, read-only below System). Deleting one is refused while it is held or an implicit role (existing rule).

The alternative is a Project Tracker seeder that writes `AuthDbContext` rows directly. It needs no framework change, but the app would then depend on the auth module's tables and the seeding rules would be copied by every app. I recommend the seam. If you prefer the app-only seeder, the rest of the design does not change.

**Names.** "Project Viewer" and "Project Member" avoid clashing with an organization's own "Member" role.

## 4. Permission keys (D4, D5)

`ProjectTrackerPermissionDefinitions : IPermissionDefinitionProvider` registered with `AddPermissionDefinitions<T>()`. Module `projects`, resource `projects`. Each key has the Description and TranslatorNote the GU-118 test demands.

| Key | Level | Requires | Enforced by |
|---|---|---|---|
| `projects.projects.read` | Read | | `GET /api/projects/{id}` at the project, the project's pages |
| `projects.projects.create` | Write | `projects.projects.read` | `POST /api/projects` at the organization |
| `projects.projects.update` | Write | `projects.projects.read` | `PUT /api/projects/{id}` (details, key, access level) at the project |
| `projects.projects.delete` | Write | `projects.projects.read` | `DELETE /api/projects/{id}` at the project |

`ProjectTrackerPermissionDefinitionsTests` (exists, passes on an empty set today) now checks four keys. The web's `PermissionKeys` gets the four constants, and `WebPermissionKeysTests` compares them with the API's.

**Where each check runs.** `ProjectService` is the security boundary and checks explicitly with `HasPermissionAtScopeAsync(user, key, scope)`, whatever scope the request names: `create` at the organization (together with `CanCreateUnderAsync`, as today), `read`, `update` and `delete` at the project's own scope.

**Organization administrators (Requirement 4.2).** The project level does not inherit roles, so a Tenant Admin's Admin role does not count inside a project. They still may enter every project (they hold `auth.scopes.delegate`) and could give themselves any role there. So the three project keys also pass for a caller who holds `auth.scopes.delegate` at the organization: refusing them would only add a step. This is one private helper, `CanAtProjectAsync(key, project)`, and an integration test pins it (a Tenant Admin reads, updates and deletes a Private project they hold no role in; a Member of the organization with a custom role holding `projects.projects.update` at the organization but not at the project does not).
## 5. Project data

```
Project: Id, TenantId, Name, Key (current), Description, AccessLevel, audit fields
ProjectKey: Id, TenantId, ProjectId, Key, IsCurrent, CreatedAt
enum ProjectAccessLevel { Private = 0, Limited = 1, Open = 2 }
```

- `Name` unique per organization, ignoring case: a unique index on `(TenantId, Name)` as stored, and the service compares without case first (EF has no portable function index; the index catches the exact-case race, the service the rest).
- **Key uniqueness and aliases (D7).** `ProjectKeys` holds every key a project has had, with `IsCurrent` on the one in use; a unique index on `(TenantId, Key)` makes a key, current or old, belong to one project even when two requests race (the guard lives in one table, the `Projects.Key` column is a copy for reads). Creating a project inserts its first row; changing a key sets the old row's `IsCurrent` false and inserts the new row, in one `SaveChanges`. An old key can come back to the same project (its row is reused); no other project can take it.
- `ProjectScopeHierarchy.FindByKeyAsync` looks the key up in `ProjectKeys` (any row), so an old address resolves to the same scope. The returned node carries the current key; the web already replaces an address whose key differs from the stored form (GU-117: lower case becomes upper case), so an old key redirects with no new code.
- **Access level (D3).** `AccessLevel` is stored on the project and applied as the implicit role: Private clears it, Limited sets Project Viewer, Open sets Project Member (`IScopeAccessService.SetImplicitRoleAsync`; role ids found by the names the seeder defines). One write path, `ProjectService`, sets both, so the column is the answer the pages display and the implicit role is what the checks use. If the implicit role is changed through the framework's scopes endpoint behind the app's back, the page still shows the column; `ProjectService` reapplies the role the next time the level is saved. The gap analysis lists this.
- Sequence for create: check, save the project and its key row, `OnScopeCreatedAsync` (creator becomes Project Admin), set the implicit role; if either step after the save fails, delete the row (the existing undo). Update: save, then set the implicit role if the level changed; if that fails the level is restored. Delete: `OnScopeDeletedAsync` (this removes the implicit role, memberships, assignments, roles and policies the project owns), setting values, then the rows (the existing order); `ProjectKeys` rows go with the project.

## 6. API

`ProjectsController` (thin), `ProjectService : BaseService`.

| Route | Result |
|---|---|
| `GET /api/projects` | The projects the caller may open, paged (name, key, description, access level); search by name or key; sorted by name (the directory's order). Built on `IScopeDirectoryService.ListChildrenAsync` (the same reach rule as the sidebar and the picker: everything for someone who may manage below, else memberships and implicit roles), then the app's rows for those ids. 10,000 projects stay paged in the database. |
| `GET /api/projects/{id}` | One project; needs `projects.projects.read` at it. Not found and not allowed are the same `404`. |
| `GET /api/projects/key-suggestion?name=` | A free key (exists), free meaning not in `ProjectKeys`. |
| `POST /api/projects` | Create (Requirement 2). `201`. |
| `PUT /api/projects/{id}` | Name, key, description, access level. A key change keeps the old key. `409 PROJECT_KEY_TAKEN` and `409 PROJECT_NAME_TAKEN` carry the field in `errors` (GU-92's field errors), so the dialogs show them under the field. `KEY_CANNOT_CHANGE` is removed. |
| `DELETE /api/projects/{id}` | Delete (Requirement 5). The typed confirmation is the web's; the API is not asked for it. |

`ProjectDto` gains `AccessLevel` (a number on the wire, like the other enums; the web has a label table).

## 7. Web

- **Keys and API:** `api/projects.ts` (list, get, create, update, delete, suggestion), `ProjectDto`, `PermissionKeys.Projects*`.
- **Create** (`NewProjectForm`, now a dialog used by the sidebar, the Projects page and the first screen): name, key (suggested, editable), description, access level (Private default). Disabled with the reason without `projects.projects.create` at the organization (existing `PermissionButton`). The organization's first screen shows "Create your first project" or "No projects yet" by the same permission.
- **Projects page** (gear): the `GET /api/projects` list with name, key, access level; search; paging; each row opens the project.
- **Sidebar:** the five most recently opened projects (`recentProjects.ts`: pure functions over a list, stored in `localStorage` under the person's and the organization's ids; opening a project moves it to the front; a project that no longer resolves is dropped when the sidebar finds it gone, from the same query that lists them) and "View all projects". With no recent projects it shows the first five the person can open, so a new person sees something. The search box stays.
- **Project header:** an actions menu (Project settings, Delete project), each item enabled by its key at the project.
- **Project settings:** a page at the project's administration (`/projects/{key}/admin/project`, in `adminPaths.ts` beside Members and Roles) with the sections of Requirement 5: **Details** (name, key with the "old addresses keep working" note, description), **Access** (the three levels, each saying what it gives), **People** (a link to the members page at the project, which exists), **Delete** (the key typed in a `ConfirmDialog` variant). After a key change the page replaces its address with the new key.
- **Labels and help:** every string goes through the existing text helpers (localizable later); the access level help texts are written once in `projectAccessText.ts` with a unit test.

## 8. Tests

**Unit (app).** `ProjectKeysTests` (renamed, plus the alias rules), `ProjectPermissionDefinitionsTests` (the four keys follow the convention and have texts), `ProjectServiceTests` for the order of steps and the undo on failure (NSubstitute, as `WorkspaceService`'s are today), access level to implicit role mapping, key change with alias and the `409` cases.
**Unit (framework).** `BuiltInRoleSeederTests` with a test provider (creates, updates the keys, is idempotent, rejects an unknown key, never deletes).
**Integration (app, Testcontainers).** Create as Tenant Admin: Project Admin held, the key row exists, the implicit role is none. Create without the key: `403`. Limited: an organization member with no row opens the project, reads it, cannot update it. Open: same member holds `projects.projects.read`. Private: the member gets `404`. A level change applies on the next request. The list shows Limited and Open projects to a member and Private ones to Tenant Admins only. Key change: the old address resolves to the same scope; the old key cannot be taken by another project, from either side of the race (unique index test). Delete: members, roles, implicit role, key rows, setting values go. Tenant isolation test stays.
**Web unit.** `recentProjects`, the access level text and the permission gating helpers, `showsDefaultRole`.
**e2e.** New `projects.spec.ts` (TESTING.md Part 13): first project from the first screen, create from the sidebar, access levels with a second person, key change and the old address, delete with the typed key. Parts 7 to 11 and their specs follow the rename.

## 9. Pull requests

1. **113a:** the rename (app, web, tests, docs), the new migration, the default role box rule. No new behavior otherwise. About 40 files by renames, mechanical; reviewed by the grep and the green suites.
2. **113b:** the keys and definitions, the built-in role seam and seeder (or the app seeder), `ProjectService` authorization, `GET /api/projects`, create dialog, first screen, Projects page, sidebar recent.
3. **113c:** access level, key aliases and `ProjectKeys`, update and delete, project header menu, settings page, `projects.spec.ts`, TESTING.md part.

The order is chosen so each PR leaves the suites green and the app usable. The tasks file will name the files per PR.

## 10. Not done

Issues, starred projects, project categories or avatars, archiving, and a framework-level default role per scope level.

## 11. Gap analysis

Checked against the code after the design was approved. Each row is handled in the sections or tasks named.

| # | Finding | Handling |
|---|---|---|
| G1 | The scope chain (name and key) is cached for 15 minutes (`IScopeChainService`), so a renamed project or a changed key would show the old values in the header and the sidebar. | `ProjectService.UpdateAsync` calls `IScopeChainService.Evict` for the project after a name or key change (it exists); an integration test reads the chain after a change. |
| G2 | The directory lists children by name only. | The list sorts by name; the requirement's "sorted" means by name. Search keeps matching name and key (`ProjectScopeHierarchy` already does). |
| G3 | A unique index on the lower-cased name is not portable in EF. | Section 5: exact index plus a case-insensitive check in the service. |
| G4 | Setting the implicit role needs `auth.roles.assign` at the project (or `auth.scopes.delegate` above) and the role's permissions. A custom role with `projects.projects.update` alone cannot change the access level. | The service returns the framework's `403` and leaves the level as it was (the restore step). The settings page enables **Access** only when the person can, and says why when not. Project Admin and Tenant Admin always can. |
| G5 | Roles owned at System show in every organization's Roles and Policies pages as inherited ("defined above"), including the Project Viewer and Project Member policies. | Accepted: they are real and explain what a Limited or Open project gives. The texts name them. |
| G6 | The seeder must run after the permission catalogue is synced (order 10) and the level rows exist. | `BuiltInRoleSeeder.Order` is 30 (after `LevelAdminSeeder`, 20). An unknown key fails startup with the key named. |
| G7 | The access-level column and the implicit role can drift if someone calls the framework's scopes endpoint directly. | Accepted and documented in TESTING.md: the project page shows the level set through the app. The e2e and integration tests set it only through the app. |
| G8 | Custom roles: an organization or a project may still create its own roles and policies. | Unchanged: a role owned at the organization is assignable at its projects; a role owned at a project is assignable there. Nothing in this story blocks it; the project's Roles page keeps working. |
| G9 | The dev scripts and e2e seed data that create projects (`dev-setup.ps1`, `Case A`, `Case B`) use the old route. | Task 1 greps `scripts/`, the e2e helpers and the dev controller. |
| G10 | The session token's scope claim and the `X-GroundUp-Scope` header carry the level key (`workspace:{id}`). | Old tokens become invalid with the dev reset, and nothing is deployed. No compatibility. |

The creator's first project and "No projects yet" screens depend on one query for the person's openable projects; the sidebar and the page share it (one cache key family, invalidated by create, update and delete).