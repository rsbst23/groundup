# Tasks: Object-level security (GU-40)

Requirements and design approved (2026-12-22); the gap analysis and Rob's answers are at the end of the design. One numbered task at a time, then stop for Rob's review. Task 1's results may change the later tasks; they are updated before task 2 starts.

## PR 1 (40A-1): the performance test

- [x] 1. Measure before building
  - [x] 1.1 `perf/GroundUp.Security.Performance` (console, in the solution, not in the test suites): a Testcontainers Postgres (pinned image); prototype tables (grants, effective grants with pair keys) and a secured table with millions of rows; a container tree of thousands of containers several levels deep; roles, policies, grants with Denies
  - [x] 1.2 Measurements (Requirement 1): first page with exact and capped counts, fetch by id, set-based check on 100,000 records, Implied and Explicit, one role and many, across many scopes, containers against single-record grants; pair key against scope and role matching (E2)
  - [x] 1.3 Recompute in C# (E4): a top grant, a deep Deny, a large subtree move, at 5,000 and 50,000 containers
  - [x] 1.4 Timings against D20 and query plans recorded in the design's last section; the decisions they settle (E2, E4, where Apply runs, the count option); tasks below updated if needed
  - **Stop: Rob reviews the results and PR 1. Open the PR.**

## PR 2 (40A-2): the foundation

- [x] 2. Core types and access resolution
  - [x] 2.1 `GroundUp.Core.Security`: `IRecordAccessResolver` (for the current person, an `AsUser` block's, or a given one for Q3), `RecordAccess`, `ScopeAccess`, `AccessMode`, `RecomputeMode`, `CountMode`, `IRecordAccessScope` and `RecordAccessScope` (`AsSystem(reason)`, logged; `AsUser(userId)`), `AccessPairKey` on `NameBasedGuid` (version 5, no package)
  - [x] 2.2 Moved: the projects `GroundUp.Security.Core` and `GroundUp.Security.Repositories` are created in task 3 with their first code (nothing of task 2 belongs in them)
  - [x] 2.3 The auth module's `RecordAccessResolver`: the feature from `IPermissionService`, pair keys from `GetRoleIdsAtScopeAsync` (new; the cached grants, implicit roles included, no Admin bypass), the chain's allowing and denying policies from `IPolicyRepository.GetPolicyIdsForPermissionAsync` (new), cached with the chain's versions; fails closed; registered by `AddGroundUpAuth` (replacing the module's future default). The `security.grants.*` keys and definitions moved to task 4, with the code that enforces them (GU-118)
  - [x] 2.4 Unit tests (the RFC 9562 vector, pair keys, the access scope's blocks, the resolver: keys per scope, a given or block user, no user, failing closed, the policy cache and its versions, one read per request) and integration tests (a member's key and the chain's policies, a role with no policies, a Tenant Admin and a System Admin without bypass, the policy lookup's scopes)- [x] 3. Tables, effective grants and the secured repository
  - [x] 3.1 The projects `GroundUp.Security.Core`, `GroundUp.Security.Repositories`, `GroundUp.Security.Data.Postgres` and `GroundUp.Security` (solution, `LayerRulesTests`); `GroundUp.Security.Core`: `SecurityBuilder` (`Container<T>`, `Secure<T>` with expressions, `InContainer<T>` or `RecordGrants`, display names, E1), `SecurityOptions`, `AccessGrant`, `EffectiveGrant`, `IAccessModeProvider`, `IAccessRecompute`. `GroundUp.Security` now holds `AddGroundUpSecurity` with the defaults (security Off without auth, the setup's mode); the grant service and its validators stay in task 4
  - [x] 3.2 `GroundUp.Security.Data.Postgres`: `SecurityModel.Apply(modelBuilder, module)` (`{Module}AccessGrants`, `{Module}EffectiveGrants`; `{Module}AccessRecomputes` comes with Deferred in task 4); `AccessChangeInterceptor` (container added, moved, deleted; loops and parents of another scope refused; a deleted record's grants; G2, G4, G5; synchronous saves of containers refused); `AccessRecomputer` with the advisory lock (G3) and COPY (P5); `AddGroundUpSecurityPostgres<TContext>`. `GroundUp.Data.Postgres` gains `ContextInterceptor<TContext>` so a module adds interceptors to the app's context (and the auth test factory adds them too)
  - [x] 3.3 `EffectiveGrantCalculator` (inheritance, the nearest source, Deny rows, subtrees, loops, record grants)
  - [x] 3.4 `BaseSecuredRepository` and `RecordSecurity`: the filter per mode with the feature inside it (E7, E8), Two-step for container-secured lists, Exists for single records, record grants and set checks (P2); lists name their scopes (`GetAllInScopesAsync`) or have them read first; not found, forbidden, move and create checks with the container in the record's scope (G1); `AllowedAsync`; `AsSystem` and `AsUser`. Acting on a record, or putting one in a container, also needs read there (found by the tests: a Deny of read must win over an Allow of update). The capped count moved to task 4.6: it changes `PaginatedData`, both list pipelines and the paging headers, not only security
  - [x] 3.5 The test host: `Folder`, `Document`, `DocumentRepository`, `DocumentService`, `DocumentsController`, `host.documents.*`, the migration. Unit tests (the computation, the filter's rules in memory, the builder's checks, the default modes); integration tests over HTTP with real roles (allow below, deny wins across roles, no feature, Admin without bypass, across teams, not found, forbidden, moves, create, delete, the set check, folder moves, new folders and deletes) and on two case databases of a plain context (each its own grants, Off, Implied and mixed modes, record grants, system access); all suites green  - **Stop: Rob reviews PR 2. Open the PR.**

## PR 3 (40A-3): grants, modes and the hidden entries

- [x] 4. Grants and recompute
  - [x] 4.1 `IAccessGrantService` and `AccessGrantService` (list own and inherited, grant, revoke, pending, apply), `AccessGrantRepository`, `IAccessGrantUnitOfWork`, `AccessGrantedEvent` and `AccessRevokedEvent` through `SaveAndPublishAsync`; permissions checked at the item's scope (B3); role and policy usable there (`IAccessGrantTargets`, auth's `AccessGrantTargets`). `ExplainAsync` left out (B5)
  - [x] 4.2 Immediate (recomputed in the change's transaction) and Deferred (`{Module}AccessRecomputes`, `AccessApplyRequestedEvent`, `AccessApplyListener`: marks Applying, recomputes, marks Applied; a failed run is retried). Container changes stay immediate in every mode (B1); no role or policy deletion listener (B2)
  - [x] 4.3 `SettingsAccessModeProvider` (the type's settings along the scope's chain, else the setup's defaults) and `SecuritySettingsSeeder` (`security.{type}.mode`, `security.{type}.recompute`)
  - [x] 4.4 `GroundUp.Security.Api` (`/api/access-grants`, `/pending`, `/apply`); `SecurityPermissionKeys`, `PermissionKeysAuth`, `SecurityPermissionDefinitions`; the convention's `apply` verb and `grants` resource (B4); the web app's `PermissionKeys`
  - [x] 4.5 Integration tests over the test host (grant and revoke at once, the list with inherited grants, permissions, another organization's role, twice, an unknown folder, Deferred and Apply, Implied and Off per team); the catalogue tests; all suites green
  - [x] 4.6 Moved out of this story (B6): the capped count is GU-156
- [x] 5. The Audit log and the Events page follow the grants (Q1)
  - [x] 5.1 The record's tag (scope and access key) on `AuditEntries` and on each outbox's events, written when the event is published: `IRecordAccessTagger` (Core; the security module reads the record in the change's transaction, and a record deleted in the request from where it sat), carried by the delivery context to the audit listener. Migrations: audit, Project Tracker, auth, the test host
  - [x] 5.2 `IRecordVisibility` and `RecordVisibilityFilter` (Core): the Events list and the Audit log ask, per secured type found among their tagged rows, what the reader may read (the Two-step lists), and filter in their own query, in their own database; an event's detail of a record the reader may not read is not found. Untagged rows and other types are unchanged
  - [x] 5.3 Unit tests (the rule, the filter and the one-row check agree; the query); integration tests through the outbox and the audit module (a reader with `events.read` and `audit.read` sees only the granted document's event and entry, the other's detail is not found, a deletion's event keeps its tag); all suites green. Found: two contexts' migrations made in the same second share an id in one history table, so one is skipped; the Project Tracker migration was made again  - **Stop: Rob reviews PR 3. Open the PR.**

## PR 4 (40B-1): Project Tracker's API

- [x] 6. Areas and secured issues
  - [x] 6.1 `Area`, its configuration and `ProjectTrackerAreas`; `Issue.AreaId` (and `AreaName` on reads, the list's Area filter and sort); `SecurityModel.Apply` in `ProjectTrackerDbContext`; the migration
  - [x] 6.2 `AreaService` and `/api/projects/{projectId}/areas` (J4: tree with `mayAddIssues`, create, rename, move, delete refused while it holds issues or areas, J5)
  - [x] 6.3 `IssueRepository` on `BaseSecuredRepository`; registration (Explicit, Immediate by default); `IssueService` refuses an assignee who may not read the issue, also when the issue moves, and `GET /api/projects/{projectId}/assignees?areaId=` leaves them out (Q3, J3); the delegate rule reaches the records (J1); the framework's `AccessKeysAllowedAsync` and `PeopleAllowedAsync` (J2). The assignment notice needed no change (J7)
  - [x] 6.4 Project Tracker audits the grant events (ids only, J6)
  - [x] 6.5 Integration tests: the four people of the story through the API; For You; History; the Audit log; the areas API; all suites green; push
  - **Stop: Rob reviews PR 4. Open the PR.**

## PR 5 (40B-2): the web app

- [x] 7. Areas in the web app
  - [x] 7.1 `src/api/areas.ts` and `src/api/accessGrants.ts`; the Area picker on the issue form (the areas the person may add issues to, plus the issue's own), the assignee picker on `/assignees` with the area, the Area column and filter in a project's list (a new `choice` filter kind; For you has no area column)
  - [x] 7.2 Project settings › Areas: the tree, add, add inside, rename or move, delete; the selected area's grants (inherited from where), Grant and Revoke; the mode and recompute (links to their settings), pending changes and Apply
  - [x] 7.3 Vitest; `e2e/object-security.spec.ts` (and `issues.spec.ts` on `/assignees`); TESTING.md Part 20 "Object-Level Security" (placeholders to 21 and 22)
  - [x] 7.4 The guidance of P3 and P4 in `docs/object-level-security.md`, the module's guide
  - [x] 7.5 BUILD_PHASES.md: GU-40 and Phase 12 done; tick this list
  - [x] 7.6 All suites green; push
  - **Stop: Rob reviews PR 5. Open the PR.**
- [ ] 8. After the merge: switch to main and pull; GU-40 and GU-11 to Done with comments; the next story
