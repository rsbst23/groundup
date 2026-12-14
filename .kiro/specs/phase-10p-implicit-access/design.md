# Design: Implicit Access per Scope (GU-116)

Requirements: `requirements.md` (approved). Terms: **S** is a scope with an implicit role, **P** its parent scope, **R** the role. "Qualifies at P" means an Active membership at P, or an explicit role counted at P (requirements D2).

## 1. Data

A new auth entity and table, in `GroundUp.Auth.Core` and `GroundUp.Auth.Data.Postgres`:

```csharp
public sealed class ScopeImplicitRole : BaseEntity, IAuditable
{
    public Guid LevelId { get; set; }        // S's level
    public Guid ScopeId { get; set; }        // S
    public Guid ParentLevelId { get; set; }  // P's level
    public Guid ParentScopeId { get; set; }  // P
    public Guid RoleId { get; set; }         // R
    // IAuditable
}
```

- Table `AuthScopeImplicitRoles`. Unique index `(LevelId, ScopeId)`: at most one per scope. Index `(ParentScopeId, LevelId)` for the children list (§4). FK `RoleId → AuthRoles` with Restrict, as other role references.
- "None" is no row. Setting replaces the row; clearing deletes it.
- **P is stored** so the permission check and the children list don't need the app's hierarchy (it may be in another database). Scopes don't move today (no operation reparents a tenant or an app scope). If one ever does, it must update this row, and the docs say so.
- Migration `ImplicitRoles` on `AuthDbContext`, after `AuthInitial`.

## 2. Service and API

`IScopeAccessService` (in `GroundUp.Auth.Services`, registered by `AddGroundUpAuth`, behind the permission proxy like the other auth services):

```csharp
Task<OperationResult<ImplicitRoleDto?>> GetImplicitRoleAsync(ScopeRef scope, CancellationToken ct);
Task<OperationResult<ImplicitRoleDto?>> SetImplicitRoleAsync(ScopeRef scope, Guid? roleId, CancellationToken ct);
```

`ImplicitRoleDto(Guid RoleId, string RoleName, string OwnerLevelKey, Guid OwnerScopeId, string OwnerName, string ParentLevelKey, Guid ParentScopeId, string ParentName)`. Null means none.

**Get**: the caller must be able to enter S (`ScopeEntryRule`); otherwise `404 SCOPE_NOT_FOUND`, as everywhere else for scopes they can't see.

**Set** (`roleId` null clears it), in this order:

1. S exists (`IScopeChainService`); otherwise `404`. S's parent must exist and not be System, so the chain is at least three scopes; otherwise `400 SCOPE_HAS_NO_PARENT` (new code; message: implicit roles are for scopes under an organization or deeper).
2. Set only: the role must be visible at S and assignable at S's level (`RoleGrantPolicy.FindAssignableAsync`: `404` or `400 ROLE_NOT_ASSIGNABLE_HERE`), and not built in (`400 ROLE_IS_BUILT_IN`).
3. The right: `RoleGrantPolicy.CheckAsync(caller, Guid.Empty, role, S, RoleChange.Assign, …)`. This is the grant rule with an unknown recipient: `auth.roles.assign` at S, or above with `auth.scopes.manage-below`, plus the escalation guard (`403 PERMISSION_NOT_HELD`). `IRoleAssignmentRule`s already accept an empty target. Clearing checks the right against the role being removed with `RoleChange.Remove`, so the guard about lifting Denies applies the same way.
4. Save. Bump S's cache version (`PermissionCacheVersions.Bump(S)`); every cached entry at S and below carries it. Publish `ImplicitRoleSet(scope, roleId, previousRoleId)` or `ImplicitRoleCleared(scope, previousRoleId)` through `SafeEventPublisher`.
5. Setting the same role again changes nothing and publishes nothing.

**API** (`ScopesController`, `GroundUp.Auth.Api`):

- `GET /api/scopes/{levelKey}/{scopeId}/implicit-role` returns `200` with the DTO or `null`.
- `PUT /api/scopes/{levelKey}/{scopeId}/implicit-role` with `{ "roleId": "…" | null }` returns `200` with the result.

Both are CSRF-protected like the other writes. Only the service authorizes, as usual.

## 3. The permission check

`UserRoleRepository.GetScopedGrantsAsync` becomes the union of two parts, run as **one query** (EF `Concat`, translated to `UNION ALL`), so a check costs what it costs today.

- **Explicit part:** unchanged.
- **Implicit part:** rows of `AuthScopeImplicitRoles` at the counted scopes, joined to the role's policies and permissions as the explicit part is, and kept when the user qualifies at the row's P.

  "Qualifies at P" is `EXISTS` an Active membership at P, or `EXISTS` an assignment held through an Active membership at one of **P's counted scopes**. `PermissionService` computes P's counted scopes from the chain it already has (`CountedScopes.Of(chain from P)`), and the repository builds one predicate per candidate:

  ```
  (im.ScopeId = C1 AND qualifies(P1, counted(P1))) OR (im.ScopeId = C2 AND …)
  ```

  The candidates are the counted scopes that have a parent, at most a few per chain. Only explicit assignments and memberships count, so implicit roles don't chain (requirement 2.2). The deleted-tenant filter applies to S and P.

The repository's signature takes the candidates:

```csharp
Task<OperationResult<List<ScopedGrantDto>>> GetScopedGrantsAsync(
    Guid userId, IReadOnlyCollection<Guid> scopeIds, IReadOnlyCollection<ImplicitCandidate> implicitCandidates, CancellationToken ct);
// ImplicitCandidate(Guid ScopeId, Guid ParentScopeId, IReadOnlyCollection<Guid> ParentCountedScopeIds)
```

`ScopedGrantDto` gains `Guid? ImplicitFromScopeId` (P for an implicit row, null for an explicit one). `PermissionEvaluator` ignores it: an implicit grant counts like any other, so a Deny wins and the Admin rules are unchanged. Implicit rows never carry a built-in role (§2.2), so they never make someone an Admin.

**Cache:** entries are versioned by every scope on the chain and by the user. A change of S's implicit role bumps S. Losing the membership at P bumps the user (`MembershipCascade` and `ScopeAccessRevoker` already do). Role and policy changes bump the owner's scope, which is on the chain. So every change in requirement 2.4 applies on the next request, with the cache's usual scope: one process, as today.

**Entry:** `ScopeEntryRule` already lets in anyone with a grant counted at S, so the implicit grants are enough. One case needs a closer look: R with no policies, or policies with no keys. That gives no rows with a key, but the role row itself still appears (left joins), so `Grants.Count > 0` stays true. A test covers it.

**Report:** `GetEffectivePermissionsAsync` passes `ImplicitFromScopeId` through. `GET /api/members/{userId}/permissions` adds `implicitFromScopeId` and `implicitFromName` to each source (both null for an explicit grant; the name comes from the chain).

**One read path:** `PermissionService` always calls the overload with candidates (an empty list when the chain has none). The overload without candidates stays for the grant rules and the last-admin guard, which only look at explicit roles.

## 4. Listing scopes

**Children list** (`ScopeDirectoryService.ListChildrenAsync`), for someone who may not manage below P:

1. Child ids from memberships: the user's Active memberships at the child level whose parent is P (as today, few).
2. If the user qualifies at P (one query: membership at P, or an explicit assignment at P's counted scopes), add the child ids from implicit rows: `ParentScopeId = P AND LevelId = child level` (one query, ids only, served by the index in §1).
3. With no ids, return an empty page. Otherwise call the hierarchy with the ids: `hierarchy.GetChildrenAsync(parentLevelKey, P, filter, onlyScopeIds: ids)`. It pages, searches and counts in its own database (`= ANY(@ids)` on Postgres).

That's a fixed number of queries whatever the number of children: memberships, qualification, implicit ids, and the hierarchy's page and count. About 10,000 ids in one array parameter is fine for Postgres. Far beyond that, the app's hierarchy would need to join the auth table, which only works when both are in one database. Out of scope here.

**`IScopeHierarchy.GetChildrenAsync`** gains `IReadOnlyCollection<Guid>? onlyScopeIds = null`. When it's given, only those children are returned, still paged, searched and ordered by name. This is a source-breaking change for implementers: Tenant, FlatTenant, System, the host's `TeamScopeHierarchy` and Project Tracker's `WorkspaceScopeHierarchy` all follow.

People who may manage below P get every child (step 0, unchanged).

**The tree** is built from the person's memberships and loads a branch's children through the children list. So scopes opened through an implicit role appear when their parent is expanded, not as extra anchors. 10,000 open projects shouldn't all be unfolded at sign-in.

**Search** already keeps only the matches the entry rule allows, which covers implicit grants.

## 5. Granting to someone with only the implicit role

`UserRoleService` assigns a role at S after `RoleGrantPolicy.CheckAsync`. When the recipient has no Active membership at S:

- If they hold S's implicit role (`IScopeAccessService.HoldsImplicitRoleAsync(user, S)`, internal: S has a row and the user qualifies at P), the service creates their Active membership at S in the same transaction as the assignment. It goes under their membership at P, or under the nearest Active membership above when they qualify through a counted role (`ParentMembershipId`, as `MemberManagementService` does). This happens whatever S's level's membership rule is, as for invitations (requirement D5).
- If they had a membership at S that ended, that row is reactivated (the unique index allows one membership per user and scope), as adding a person again does today.
- Otherwise it still returns `409 NOT_A_MEMBER`.

Removing someone from S, or their leaving, works as today. If S has an implicit role and they still qualify at P, they keep it. The remove endpoint's response adds `keepsImplicitRole: true`, and the members page shows "{name} still has {role} as a member of {P}".

The membership's row lock and the user version bump work as for any new membership.

## 6. Role usage and scope deletion

- `RoleRepository.GetUsageAsync` counts implicit rows; `RoleUsageDto` gains `ImplicitScopes`. A role in use there can't be deleted (`409 ROLE_IN_USE`, "used as the members' role of N scopes"). The FK backs this up.
- `ScopeLifecycleService.OnScopeDeletedAsync` deletes the implicit rows of S and of every scope below it (it already collects that subtree for memberships), in its transaction, and bumps the versions as it does now.
- Deleting a role's owner scope already refuses while the role is used elsewhere. Implicit usage counts as "used".

## 7. Project Tracker (requirement 6)

- **Access page** `s.$scope/access.tsx`, in the scope's navigation for any scope with a parent (workspaces and child organizations):
  - The title is "Access", with the text "Members of {P's name}". The choice is **No access** (private), or a role.
  - The roles come from the roles list at S filtered to those assignable at S's level and not built in. The service decides who may set it: a `403` shows its message, and the choice is read-only when `can(me, 'auth.roles.assign')` is false at S (`/auth/me`, as the other pages decide).
  - It shows the current role for everyone who can enter S.
  - The page explains in one line that explicit members are listed on **Members**.
- **Member's permissions page:** an implicit grant shows "from Members of {P}" next to the role name.
- **API client:** `api/scopeAccess.ts` (`getImplicitRole`, `setImplicitRole`), with zod schemas and query keys under the scope. A change invalidates the scope's session, tree and children queries.
- **TESTING.md:** a new part with the worked example: Ann sets up Alpha, Beta and Gamma, then Bob and Cat check what they see, then the changes.
- **E2E:** `implicit-access.spec.ts`. An organization member without a membership doesn't see a private workspace, reads but can't change one with a viewer role, and changes one with an editor role. A change applies on the next page load.

## 8. Tests

**Framework integration** (host, level `team` under Tenant, roles not inherited):

- `ScopeAccessApiTests`: get and set; every refusal of requirement 1.3; clearing; idempotent set; events published.
- `ImplicitAccessTests`: each row and bullet of the worked example (Alpha, Beta, Gamma as teams), including the Deny, the next-request changes, removing Bob from the organization, and no chaining (a team under a team with implicit roles at both, when the level allows nesting).
- Grants: an explicit grant to an implicit-only person creates the membership (requirement 5.2), reactivates an ended one (5.4), and `409` without the implicit role (5.3); removal keeps the implicit role and says so (5.5).
- Refusal at a top-level organization and at System (`SCOPE_HAS_NO_PARENT`).
- Role usage and deletion with an implicit row; scope deletion removes the rows.
- `PermissionQueryCountTests`: a check at a team with an implicit role, cold and warm. The existing numbers stay.
- `ScopeListingQueryCountTests`: the children list with 10,000 teams (some private, some with a role), searched and paged, in a fixed number of queries.

**Unit:** `PermissionEvaluator` with implicit rows (Deny wins), the candidate builder (P's counted scopes), and `ListChildrenAsync`'s merge.

**Project Tracker:** the Access page's tests (web unit) and the e2e spec.

## 9. PRs

| PR | Contents | Approximate files |
|---|---|---|
| 116a | Entity, configuration, migration, repository, `IScopeAccessService` set and get, API, error code, events, role usage, scope deletion; their tests | 15 |
| 116b | The permission check (union query, candidates, report source), granting to implicit-only people; their tests and query counts | 12 |
| 116c | `IScopeHierarchy.onlyScopeIds` and its implementers, the children list; tests and the 10,000-teams count | 10 |
| 116d | Project Tracker: Access page, permissions source, API client, TESTING.md part, e2e; ARCHITECTURE.md | 12 |

## 10. Risks and choices

- **The union query** is the riskiest part: correct qualification per candidate, and Postgres plans with the extra `EXISTS`. The query-count tests and a check of the plan with about 10,000 rows (`EXPLAIN` in a test's log) cover it.
- **Separate databases:** the implicit rows are in the auth database and the scope names in the app's. The id array in §4 bridges them; a join would need one database.
- **Cache scope:** as today, versions are per process, so on several instances a change applies when the other instances' entries expire (the permission TTL). The caching module (GU-47) is meant to fix this for everything at once.
- **Not done:** an implicit role for "anyone signed in" (Jira's site-wide access is P = the organization here), groups, and an app-wide "projects I can open" query for app data (GU-113 and GU-92 build it on the children list and the entry rule).
