# Requirements: Object-level security (GU-40)
The story of Phase 12 (GU-11). Role-based access control on the data: which records a person may see and act on, not only which features. Built on the existing roles and policies, sized for tens of millions of records, and ready for a database per case (GU-101). In Project Tracker: Areas in each project, with grants per area.

**Today:**
- A permission held at a scope covers every record in it. `IPermissionService` (auth module) resolves a person's permissions at a scope from their roles (assigned there or above, implicit roles of Open scopes), with Deny wins and a built-in Admin passing every check; cached per user and scope.
- Roles and policies are owned at a scope (GU-105); a policy has Allow or Deny per permission (GU-103).
- `BaseTenantRepository` filters every query by tenant. Repositories cannot depend on the auth module, which is optional.
- Each database context gets its outbox tables through `OutboxModel.Apply(modelBuilder, module)`, named `{Module}OutboxEvents`.
- Project Tracker's issues belong to a project (its scope); For You lists issues across projects (`ListAcrossAsync`).

## Decisions (backlog review and design discussion with Rob, 2026-12-22)
| # | Decision |
|---|---|
| D1 | **Narrow only.** A grant can remove access the scope gives, never add it: the feature permission at the scope is always needed. Widening only if a real app needs it. |
| D2 | **Roles and policies, no groups.** A grant is a role, a securable item and a policy ("Reviewer has *Document reviewer* on level A"). The policy's Allow/Deny per permission covers CRUD and an app's own actions. |
| D3 | **GroundUp provides the mechanism; the app what is protected.** GroundUp: grants, effective grants, the filter, the action check, services, events, audit. The app: its secured entities and the entities that act as containers. No framework container entity. |
| D4 | **One access key per secured record:** its container's id, its own id (single-record grants), or empty. |
| D5 | **Nested containers:** a grant covers the containers inside; one lower down can be restricted further. **Deny wins** across a person's roles and down the tree; below a Deny nothing allows again. |
| D6 | **Effective grants are stored** per securable item (its own and inherited grants). They hold policy ids, not permissions: a policy edit needs no recompute. |
| D7 | **Recompute: a switch.** Immediate (in the same database write as the change) or Deferred (changes wait; an admin applies them together, in the background so the site is not slowed). Where Apply runs is settled by the performance test: on the outbox worker if a large recompute takes seconds (its lease is 5 minutes and a long delivery holds up the others); otherwise Deferred waits for background jobs (GU-45). |
| D8 | **Modes per secured type:** Off, Implied (visible unless denied), Explicit (needs an Allow). Set at setup, changeable per scope through settings. Records without an access key are visible; an Explicit option hides them. |
| D9 | **No bypass:** a built-in Admin and a System Admin see restricted records only through a grant; giving themselves one is audited. |
| D10 | **Not found:** a record a person may not read is not found (404), so its existence is not revealed. |
| D11 | **Tables in any context.** GroundUp provides the tables' model (`{Module}AccessGrants`, `{Module}EffectiveGrants`) for any database context to apply, as the outbox does: the app's context, each case's context, or both. The app owns their migrations. |
| D12 | **Access comes in as ids.** An interface in Core gives, for a scope and a permission, the mode, the person's (scope, role) pairs and their policies that allow or deny it. The auth module implements it from its cached data; without auth, security is Off. A case database (GU-101) can implement it later. |
| D13 | **The tree is read from the app's table:** the app names a container type's parent and scope (expressions, design E1). No copy. |
| D14 | **Lists across scopes** match grants on (scope, role) pairs, in one query. Each secured record names its scope (an issue: its project). |
| D15 | **Where checks happen:** a `BaseSecuredRepository` filters every read and checks update and delete; the app's own actions are checked by the service through a set-based call (many records, one query). |
| D16 | **A performance test first:** a console project, run by hand against a Testcontainers Postgres, not in the CI suites; its results are recorded here and settle the query shape. |
| D17 | **Projects:** `GroundUp.Security.Core`, `GroundUp.Security.Repositories`, `GroundUp.Security`, `GroundUp.Security.Data.Postgres`, `GroundUp.Security.Api` (design E9). |
| D18 | **Two parts:** 40A the framework (with the performance test first); 40B the sample (Areas). |
| D19 | **The app names its containers.** "Container" is the framework's word; an app calls them what fits (Discover: levels; Project Tracker: areas, or boards). The app gives each container type a display name, used in GroundUp's messages, events and audit entries. |
| D20 | **Performance targets** (Rob: the recommendation, to revisit with real numbers): a first page of 50 with its count under 200 ms at 10 million records, a fetch by id under 20 ms, a set-based check on 100,000 records under 1 s. |

## Requirements
### Requirement 1: Performance test (first)
1. A console project builds a case-sized database in a Testcontainers Postgres: millions of secured records, a container tree several levels deep with thousands of containers, roles, policies and grants including Denies.
2. It measures, for Implied and Explicit modes: a first page of a filtered, sorted list with its count; a fetch by id; a set-based action check on 100,000 records; containers against single-record grants; a person with one role and one with many; a list across many scopes.
3. It measures recompute: a grant on a top container, a Deny deep in the tree, moving a large subtree.
4. It prints timings and query plans. The results, and any change they force to the design, are recorded in the design document before the build goes on.

### Requirement 2: Setup
1. `AddGroundUpSecurity(security => ...)` registers the module. `security.Secure<TEntity>(...)` marks a type as secured, naming its read, update and delete permissions, its default mode and its default recompute.
2. `security.Container<TEntity>(...)` names a container type with its display name, singular and plural, as resource strings (D19); its parent and scope are given as expressions (design E1).
3. A secured entity gives its scope and its access key as expressions (design E1); its columns keep the app's names.
4. A database context applies the module's model (`{Module}AccessGrants`, `{Module}EffectiveGrants`) with one call; several contexts in one app may each apply it.

### Requirement 3: Grants
1. A grant has a securable type and id, the scope it belongs to, a role and a policy. The role and the policy must be usable at that scope (owned there or above); the item must exist in that scope.
2. Services grant, revoke and list grants (for an item, for a role), with new permissions to read and to manage grants (named in the design).
3. A grant or revoke publishes an event and is written to the audit log.
4. Deleting a container removes its grants and recomputes what was below it. What happens to its records is the app's decision.

### Requirement 4: Effective grants
1. For each securable item the effective grants are its own grants and those of every container above it.
2. A person may perform action P on an item when, with the mode Explicit, one of their (scope, role) pairs has an effective grant whose policy allows P; with Implied, always unless denied. In both, no effective grant of theirs may have a policy that denies P (Deny wins, D5).
3. Single-record grants: an item that is a record has only its own grants.
4. Moving a container recomputes it and everything below it.

### Requirement 5: Recompute
1. **Immediate:** a grant, revoke or move recomputes in the same database write; it takes effect on the next request.
2. **Deferred:** changes are saved and wait; the item shows they are pending; **Apply** recomputes them together in the background, with its status (pending, applying, applied). Until then the old effective grants apply. It runs on the outbox worker if the performance test shows a large recompute takes seconds; otherwise Deferred is offered once background jobs exist (GU-45) (D7).
3. The default is set at setup per secured type and can be changed per scope through settings.

### Requirement 6: Access resolution
1. The Core interface (D12) gives the mode, the (scope, role) pairs and the allowing and denying policy ids, once per request and cached with the auth module's data (invalidated as it is).
2. Without the auth module every secured type is Off.
3. A built-in Admin and a System Admin get no bypass (D9).

### Requirement 7: The secured repository
1. Every read (list, count, fetch by id, export, a list across scopes) returns only the records the person may read; the rest are not found.
2. Update and delete need the type's update or delete permission on the record's current item; putting a record into a container (create, or moving it) needs the create or update permission on the target container too.
3. The filter is applied inside the database query: paging, counts and sorts stay correct.
4. Derived repositories keep their query hooks; the filter cannot be skipped by them.

### Requirement 8: The app's own actions
1. A service asks whether the person may perform action P on a set of records (by id or by filter) and gets back the ones allowed, in one query.
2. The feature permission at the scope is required as well (D1).

### Requirement 9: Modes
1. **Off:** feature permissions only; the filter adds nothing to the query.
2. **Implied** and **Explicit** as in Requirement 4.
3. Records without an access key are visible; in Explicit an option set at setup hides them.
4. A scope's mode is a cascading setting; changing it takes effect on the next request.

### Requirement 10: Ready for a database per case (GU-101)
1. Nothing assumes one database context: the grants, effective grants and the secured records are always in the same context, and access comes in as ids (D12).
2. A test applies the model to two contexts on two databases and checks each one's records against its own grants.

### Requirement 11: Project Tracker (40B)
1. **Areas:** a tree in each project; an issue has one area or none; the issue form and list show it and filter by it.
2. **Project settings › Areas:** the tree (create, rename, move, delete), each area's grants (role and policy), the mode and the recompute switch, and Apply when Deferred.
3. Issues are secured: list, For You, the issue page and History follow the grants; an issue you may not read is not found.
4. **TESTING.md Part 20 "Object-level security"** walks the story of Dana, Sam, Carl and Ann (BUILD_PHASES.md, Phase 12); the placeholders move to 21 and 22. `e2e/object-security.spec.ts` runs it.

### Requirement 12: Tests
1. Unit tests for the rules (inheritance, Deny wins, modes, pairs) on the expressions.
2. Integration tests on real Postgres for every boundary: lists, counts, fetch, update, delete, move, across scopes, across organizations, Immediate and Deferred, policy edits, two contexts.
3. The architecture tests keep the layer rules: repositories reach access only through the Core interface.

## Open questions for the design
1. The permission keys for reading and managing grants (GU-118 convention; no app words such as "project").
2. If the 200 ms target cannot be met because of the count itself (counting millions of rows is slow with or without security), whether a list may show an estimated count.
