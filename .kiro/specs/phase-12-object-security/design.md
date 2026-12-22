# Design: Object-level security (GU-40)
Requirements: `requirements.md` (D1 to D20). This document is how it is built. The performance test (task 1) comes first; its results are recorded in the last section and may change the query shape before anything else is built.

## Overview
```
App's entity (Issue)            App's container (Area)
  ScopeId  = ProjectId            Id, ParentId, ScopeId = ProjectId
  AccessKey = AreaId  ──────────▶
                                   {Module}AccessGrants      item, scope, role, policy      (what admins set)
                                   {Module}EffectiveGrants   item, pair key, policy, source (computed: own + inherited)

Request: IRecordAccessResolver (Core; auth implements)
  → per scope: mode, feature permission held?, pair keys (scope, role), allowing and denying policy ids
BaseSecuredRepository adds to every query:
  AccessKey is null (visible unless hidden by option)
  or  [Explicit] exists effective row (key, my pair, allowing policy)   and not exists (key, my pair, denying policy)
      [Implied]                                                          not exists (key, my pair, denying policy)
```

## Decisions made in this design
| # | Decision | Why |
|---|---|---|
| E1 | **Expressions instead of interfaces on entities.** `security.Secure<Issue>(s => s.Scope(i => i.ProjectId).AccessKey(i => i.AreaId))`; `security.Container<Area>(c => c.Parent(a => a.ParentId).Scope(a => a.ProjectId).Named(...))`. Replaces the interfaces of Requirement 2.2 and 2.3. | The app's columns keep their own names (`AreaId`, not `AccessKey`), the entities stay plain, and the expressions translate to SQL. |
| E2 | **A pair key per (scope, role):** a name-based UUID (version 5, SHA-1) of the scope id and the role id, stored on each effective row. The resolver returns the person's pair keys; the filter is `PairKey = ANY(@keys)`. | One indexed column instead of matching two; EF translates a list `Contains` to `= ANY`. Collisions are not a practical risk with SHA-1 over two ids. Alternative, if the test favours it: match `ScopeId` and `RoleId` per scope. |
| E3 | **Effective rows hold the source.** Each row records the item it was granted on (itself or an ancestor). | Explanations ("Sam sees Pen tests through Security team on Security") and recomputes of a subtree. |
| E4 | **Recompute in C#, not in SQL.** Load the scope's container tree (id, parent) and its grants, compute the effective rows of the changed subtree, replace them (delete, then insert in batches). | Provider-agnostic (no recursive CTE in a repository); a tree of thousands of containers fits in memory. The test measures 50,000. |
| E5 | **Container changes are caught on save.** A save interceptor sees a container added, moved (parent changed) or deleted, and recomputes (Immediate) or records the subtree as pending (Deferred) in the same transaction. | The app cannot forget to call anything. |
| E6 | **Pending work in a table:** `{Module}AccessRecomputes` (scope, root item, requested at and by, status). Apply takes them, recomputes, marks them applied. | Deferred needs to know what waits; the status shows on the page. |
| E7 | **Feature permission inside the filter as well.** The resolver says, per scope, whether the type's read permission is held; scopes without it are excluded by the filter, not only by the service. | D1 holds even if a caller forgets the service check; lists across scopes get it for free. |
| E8 | **Modes per scope inside one query.** A list across scopes groups its scopes by mode: `(scope in Off) or (scope in Implied and no deny) or (scope in Explicit and allow and no deny)`. | Projects of one organization may use different modes. |
| E9 | **Five projects** instead of four: `GroundUp.Security.Core` (types, DTOs, validators), `GroundUp.Security.Repositories` (`BaseSecuredRepository`, the grant repository), `GroundUp.Security` (services, recompute, interceptor registration), `GroundUp.Security.Data.Postgres` (the model, the interceptor, batch writes), `GroundUp.Security.Api` (controller). `IRecordAccessResolver` and `RecordAccess` are in `GroundUp.Core`. | The layer rules: apps' repositories derive from a Repositories-layer class; auth implements the resolver without referencing the module. |
| E10 | **Counts:** exact by default; per secured type an option counts up to a cap (default 10,000) and reports "more than 10,000". | Rob: an estimate is fine for some apps, others need exact. A capped count is the same in every database and never wrong below the cap. |

## Setup
```csharp
builder.Services.AddGroundUpSecurity(security => security
    .Container<Area>(c => c
        .Parent(a => a.ParentId)
        .Scope(a => a.ProjectId)
        .Named(Resources.Area, Resources.Areas))
    .Secure<Issue>(s => s
        .Scope(i => i.ProjectId)
        .AccessKey(i => i.AreaId)
        .Permissions(read: IssueKeys.Read, update: IssueKeys.Update, delete: IssueKeys.Delete, create: IssueKeys.Create)
        .Mode(AccessMode.Explicit)
        .Recompute(RecomputeMode.Immediate)
        .HideRecordsWithoutKey(false)
        .Count(CountMode.Exact)));
builder.Services.AddGroundUpSecurityPostgres<ProjectTrackerDbContext>();   // the interceptor for this context
```
In the context: `SecurityModel.Apply(modelBuilder, "ProjectTracker")` adds `ProjectTrackerAccessGrants`, `ProjectTrackerEffectiveGrants`, `ProjectTrackerAccessRecomputes`. A case context calls it with its own module name; several contexts may each call it (Requirement 10). The app adds a migration for each context that applies it.

## Tables
| Table | Columns | Keys and indexes |
|---|---|---|
| `{Module}AccessGrants` | Id, TenantId, ScopeId, ItemType, ItemId, RoleId, PolicyId, audit fields | Unique (ItemType, ItemId, RoleId, PolicyId); index (TenantId, ScopeId); index (RoleId) |
| `{Module}EffectiveGrants` | ItemId, PairKey, PolicyId, SourceItemId, ScopeId | Primary key (ItemId, PairKey, PolicyId); index (SourceItemId) |
| `{Module}AccessRecomputes` | Id, TenantId, ScopeId, ItemType, RootItemId, RequestedAt, RequestedBy, Status, AppliedAt | Index (Status, ScopeId) |

No foreign keys to roles and policies (they may live in another context, as the auth tables do today) or to the app's tables (the item type varies). Deleting a role or policy removes its grants through an auth event handled by the module (a durable listener), and recomputes.

## Access resolution (`GroundUp.Core`)
```csharp
public interface IRecordAccessResolver
{
    Task<RecordAccess> ResolveAsync(string permissionKey, IReadOnlyCollection<ScopeRef> scopes, CancellationToken ct = default);
}
public sealed record RecordAccess(IReadOnlyList<ScopeAccess> Scopes, IReadOnlyList<Guid> AllowingPolicies, IReadOnlyList<Guid> DenyingPolicies);
public sealed record ScopeAccess(ScopeRef Scope, bool FeatureHeld, IReadOnlyList<Guid> PairKeys);
```
- The auth module implements it from the data `IPermissionService` already caches: the roles counted at each scope (assigned there or above, implicit roles), the policies that allow or deny the key. A built-in Admin and a System Admin get their real roles' pairs, no bypass (D9); `FeatureHeld` follows today's rule (they hold every feature).
- The mode of each scope is read from settings by the module (`security.{type}.mode`, cascading), not by the resolver.
- Without auth: the module registers a resolver that reports every secured type Off (Requirement 6.2).
- Cached per request; the auth caches and their invalidation are reused.

## The secured repository
`BaseSecuredRepository<TEntity, TDto> : BaseTenantRepository<TEntity, TDto>`:
- Composes its filter after the tenant filter and before the derived class's query hook, as the tenant filter is composed today; a derived hook cannot remove it.
- Lists, counts, fetch by id, export, and `GetAllAsync` across scopes use it. A record the filter removes is not found (404).
- `UpdateAsync` and `DeleteAsync`: the record must pass the filter for the type's update or delete permission. If the access key changes (moved to another container) or a record is added with one, the target must pass for update or create (Requirement 7.2).
- `CanAsync(permissionKey, IQueryable<TEntity> records)` returns the ids allowed, for an app's own action (Requirement 8): the same filter for that permission over the given records, one query.

## Grants
- `IAccessGrantService` (in `GroundUp.Security`): `ListAsync(item)`, `ListForRoleAsync(role)`, `GrantAsync(item, role, policy)`, `RevokeAsync(grantId)`, `ApplyAsync(scope)`, `PendingAsync(scope)`, `ExplainAsync(item, userId)`.
- Validation (FluentValidation in Core): the item exists in the scope (through its container or secured type), the role and policy are usable at the scope.
- Each change saves and publishes in one write (`SaveAndPublishAsync`): `AccessGrantedEvent`, `AccessRevokedEvent`, `AccessAppliedEvent`. Project Tracker audits them with `audit.Event<T>`.
- **Permissions** (Core constants, auth definitions, GU-118 rules: no app words; the access level is Permissions management for the changes):

| Key | Allows |
|---|---|
| `security.grants.read` | See an item's grants and who sees it |
| `security.grants.create` | Grant a role a policy on an item |
| `security.grants.delete` | Revoke a grant |
| `security.grants.apply` | Apply pending changes (Deferred) |

## Recompute
- **Immediate:** the grant service and the interceptor call the recompute in the same transaction: load the scope's tree and grants, compute the subtree under the changed item, replace its effective rows.
- **Deferred:** they add a `{Module}AccessRecomputes` row instead. **Apply** publishes `AccessApplyRequestedEvent`; a durable listener takes the scope's pending rows, merges overlapping subtrees, recomputes, marks them applied. If the performance test shows a large recompute takes more than a few seconds, Deferred is not offered until background jobs exist (D7), and only Immediate is built now.
- Recompute writes no secured records (Requirement 4).

## API (`GroundUp.Security.Api`)
`GET /api/access-grants?itemType=&itemId=`, `POST /api/access-grants`, `DELETE /api/access-grants/{id}`, `GET /api/access-grants/pending?scope=`, `POST /api/access-grants/apply`, `GET /api/access-grants/explain?itemType=&itemId=&userId=`. Thin; the service checks the permissions at the item's scope.

## Project Tracker (40B)
- **`Area`**: Id, TenantId, ProjectId, ParentId, Name, Order; `ProjectTrackerAreas`, unique (ProjectId, ParentId, Name). `AreaService` and `/api/projects/{key}/areas` (tree, create, rename, move, delete; a delete with issues in it is refused until they are moved). Permissions: the project's settings permission.
- **`Issue.AreaId`** (nullable); the issue form has an Area picker (the areas the person may put issues in); the list has an Area column and filter.
- `IssueRepository` derives from `BaseSecuredRepository`; `ListAsync`, `ListAcrossAsync` (For You), `FindByKeyAsync`, History's check follow the grants.
- **Project settings › Areas**: the tree on the left; on the right the selected area's grants (role, policy, inherited from where), Grant and Revoke; the project's mode and recompute; when Deferred, "N changes waiting" and Apply with its status.
- **TESTING.md Part 20** and `e2e/object-security.spec.ts`: the story in BUILD_PHASES.md (Dana, Sam, Carl, Ann); the placeholders become 21 and 22.

## Tests
- **Unit:** the effective-row computation (inheritance, deny below, moves), the filter expression per mode, pair keys, validators.
- **Integration (Testcontainers):** a secured test entity and container on the framework's test host: lists, counts, fetch, update, delete, move, across scopes with mixed modes, across organizations, Immediate and Deferred, policy edits (no recompute), role deletion, two contexts on two databases.
- **Project Tracker integration:** issues through the API for the four people of the story.
- **Architecture:** the new projects in `LayerRulesTests`.
- **Performance** (`perf/GroundUp.Security.Performance`, by hand): Requirement 1.

## Performance test results
To be filled in by task 1: data sizes, timings against D20, query plans, and the decisions they settle (E2's pair key or per-scope match, E4's recompute in C#, where Apply runs, the count option).

## Gap analysis (2026-12-22)
Fixed in this design:
| # | Gap | Fix |
|---|---|---|
| G1 | A record could point at a container of another scope (an issue in WEB with an area of API). | The secured repository refuses an access key whose container is not in the record's scope (validation error). |
| G2 | Deleting a secured record left its single-record grants behind. | The interceptor removes a deleted record's grants and effective rows in the same write. |
| G3 | Two recomputes in one scope at once (two admins, or Apply and an Immediate change) could interleave. | Recomputes of a scope are serialized with a Postgres advisory lock on the scope id (`GroundUp.Security.Data.Postgres`). |
| G4 | Moving a container under its own descendant would make a loop. | The interceptor refuses it before saving (and the recompute never follows a loop). |
| G5 | In Deferred, a new container would have no effective rows until Apply: hidden from everyone in Explicit. | Creating a container always computes its rows at once (a copy of its parent's), whatever the recompute mode. Moves and grants wait. |
| G6 | The mode and recompute settings are per secured type, which only the app knows. | At startup the module seeds one setting definition per secured type (`security.{type}.mode`, `security.{type}.recompute`) with the setup's defaults; changing them needs the settings permissions of that scope. |
| G7 | A person's role changes (added to Security team, removed from Developer). | Nothing to recompute: pairs are worked out per request; the auth cache invalidation already clears them. |
| G8 | Changing a scope's mode (Implied to Explicit). | No recompute: the effective rows are the same in every mode; it takes effect on the next request. |

Questions for Rob:
| # | Gap | Recommendation |
|---|---|---|
| Q1 | **The Audit log and the Events page leak restricted records.** An organization admin with `audit.read` or `events.read` sees the changes and full content of every issue, including ones in areas they may not read. That contradicts D9 (no bypass). | Hide them: audit entries and stored events of a secured record keep its scope and access key, and those pages apply the same check (read permission of the record's type). Entries of records without security are unchanged. |
| Q2 | **Background work has no signed-in person.** A durable listener or a job that reads secured records (the assignment notice reading an issue) would see nothing. | An explicit, logged system access (`access.AsSystem()`), usable only from code, never taken from a request; the framework's listeners use it only where they must. |
| Q3 | **Assigning an issue to someone who may not read it** (Carl assigned a pen test) gives him a notice about an issue he cannot open. | Refuse it with a clear message ("Carl cannot see issues in Pen tests"); the assignee picker leaves such people out. Needs a check for another person, which the explain call already does. |

Rob's answers (2026-12-22):
- **Q1, agreed.** `AuditEntries` and the outbox's events gain the record's scope and access key (nullable; migrations for the audit context and each outbox). The Audit log and the Events page apply the secured type's read check to entries of secured records, in the query, with the same resolver. Entries of other records are unchanged. History already checks the issue.
- **Q2, agreed, with work under a specific person.** Background work runs as a person by default: the outbox worker already runs a durable listener as the user whose change raised the event (`AmbientIdentity`), and the secured repository resolves access for that user. Background jobs (GU-45) will do the same for the user who queued the job. Where a piece of work must see everything, it asks for it explicitly: `IRecordAccessScope.AsSystem(reason)`, usable from code only (never from a request), logged with the reason. `AsUser(userId)` runs a block as a given person.
- **Q3, agreed.** `IssueService` refuses an assignee who may not read the issue (validation error naming the person and the area); the assignee picker leaves them out. The check for another person uses the resolver with that person's id.