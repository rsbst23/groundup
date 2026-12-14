# Requirements: Implicit Access per Scope (GU-116)

## Context

Second story of Project Tracker (GU-114, brief `.kiro/specs/jira-light/brief.md`, gap G3, decision D4). Jira's project access levels give every member of the site a role in a project without a row per person: **Private** (only people with a role in the project), **Limited** (everyone has the Viewer role), **Open** (everyone has the Member role). Project Tracker needs the same for its projects under an organization; the framework provides the mechanism, the app names the levels.

What exists (main after GU-115):

- **Roles count by level, not by scope.** The permission check reads grants at the counted scopes: the scope, then each ancestor while the level below inherits roles (`InheritsRoles`). Tenant inherits; a level such as Project Tracker's Workspace (the future Project) does not, so an organization's role does not count inside a workspace until it is granted there. There is no way to say "this one workspace is open to the organization".
- **Entering a scope** (`ScopeEntryRule`): a System Admin, an Active member there, someone with any grant counted there, or someone holding `auth.scopes.manage-below` above it. Tenant Admins hold every key, so they already enter every child scope, private ones included.
- **Listing scopes** (`ScopeDirectoryService`): the children list, the tree and the search show every child to someone who may manage below the parent, else only the scopes the person is an Active member of, built in memory from their memberships ("a user has few").
- **Granting a role at a scope** needs the person to be an Active member there (`409 NOT_A_MEMBER`).
- **Caching**: permission entries carry the versions of every scope on the chain and the user's version, so a change at a scope or to a person's memberships applies on the next request.

## Decisions (with Rob)

| # | Decision |
|---|---|
| D1 | The framework stores an **implicit role** per scope in the auth module: "the members of the parent scope hold role R here", or none. Not a setting: settings are cached for 15 minutes on other instances, and this is permission data. The application maps its own names onto it (Project Tracker in GU-113: Private = none, Limited = its Viewer role, Open = its Member role). |
| D2 | **Who receives it**: anyone with an Active membership at the parent scope, or with an explicit role counted at the parent scope (a parent organization's member in a child organization's project). |
| D3 | **Who may set it**: as for granting R to everyone at the scope: `auth.roles.assign` at the scope (or above with `auth.scopes.manage-below`), with the escalation guard (the setter holds R's permissions there). R must be visible at the scope and assignable at its level. |
| D4 | **The members list shows explicit members only**; people who only have the implicit role are not listed. |
| D5 | **Granting an explicit role to someone who only has the implicit role creates their membership** at the scope, as invitations do. |
| D6 | **Listings**: the children list, the tree and the search include scopes the person can open through an implicit role, paged in the database (about 10,000 children). Cross-scope queries of the app's own data (G6, "my issues in every project") stay with the app (GU-113, GU-92); the framework says which scopes a person can open. |
| D7 | The framework's tests use the host's `team` level with no implicit role, a viewer role and a member role. |
| D8 | So the decisions can be tried by hand before projects exist, Project Tracker's **workspace page gets the choice** ("Organization members' role": none or a role assignable to workspaces), and the testing manual gets a part for it. GU-113 turns workspaces into projects and the choice into Private, Limited, Open. |

## A worked example

Organization **Acme** with three workspaces. The organization owns two roles assignable to workspaces: **Viewer** (`items.read`) and **Editor** (`items.read`, `items.write`).

| Workspace | Organization members' role |
|---|---|
| Alpha | none (private) |
| Beta | Viewer |
| Gamma | Editor |

People: **Ann** is Tenant Admin of Acme; **Bob** and **Cat** are members of Acme with no other role; **Dan** is not in Acme. Bob also holds Editor in Alpha (an explicit grant). Cat holds a role in Beta whose policy denies `items.read`.

| | Alpha | Beta | Gamma |
|---|---|---|---|
| Ann (Tenant Admin) | sees, manages | sees, manages | sees, manages |
| Bob (member, Editor in Alpha) | reads, writes (explicit) | reads | reads, writes |
| Cat (member, Deny in Beta) | not listed, cannot enter | listed, cannot read (the Deny wins) | reads, writes |
| Dan (not in Acme) | nothing | nothing | nothing |

- Beta's and Gamma's member lists show only people with an explicit membership: Bob in Alpha, Cat in Beta.
- Ann makes Cat Editor in Gamma: Cat gets a membership in Gamma; she now appears in Gamma's member list, and keeps Editor there even if Gamma becomes private.
- Ann sets Beta to none: on Bob's next request Beta disappears from his list and he cannot enter it. Cat still enters Beta (she has an explicit membership there).
- Ann removes Bob from Acme: on his next request he loses Beta and Gamma; his Alpha membership follows Alpha's membership rule, as today.

## Requirements

### Requirement 1: The implicit role at a scope

1. A scope whose parent is not System has at most one implicit role, none by default. System and the scopes directly under it (top-level organizations) have none: members of System are not members of an organization, and organizations stay isolated.
2. `IScopeAccessService` (auth services) reads, sets and clears it; the API exposes it as `GET` and `PUT /api/scopes/{levelKey}/{scopeId}/implicit-role` with `{ "roleId": "…" }` or `{ "roleId": null }`. Reading needs entry to the scope; the response names the role (id, name, owner).
3. Setting is refused when:
   - the scope is System or its parent is System (`400 SCOPE_HAS_NO_PARENT`);
   - the role is not visible at the scope or not assignable at its level (`404`, `400 ROLE_NOT_ASSIGNABLE_HERE`, as for grants);
   - the role is a built-in Admin role (`400 ROLE_IS_BUILT_IN`);
   - the caller may not grant the role there (D3: `403`, with the escalation guard's message when that is the reason).
4. Clearing needs the same right as setting (without the escalation guard).
5. A role used as an implicit role cannot be deleted (`409 ROLE_IN_USE`, as for a held role). Deleting a scope (`IScopeLifecycleService.OnScopeDeletedAsync`) removes its implicit role.
6. Setting, changing and clearing publish events (`ImplicitRoleSet`, `ImplicitRoleCleared`) through the event bus, as the role and policy changes do.

### Requirement 2: Who holds it

1. A user holds the implicit role of scope S when they have an Active membership at S's parent, or an explicit role counted at S's parent (D2).
2. Implicit roles do not chain: the implicit role of S's parent does not by itself give S's implicit role.
3. A System Admin needs nothing (they pass every check already).
4. Losing the parent membership, or the scope's implicit role changing, applies on the next request (the cached entries carry the versions that change).

### Requirement 3: The permission check

1. The implicit role's grants join the explicit grants at S. Below S they count as S's other grants do: at child scopes whose level inherits roles.
2. The GU-103 rules are unchanged: a Deny wins, whether it comes from the implicit role or an explicit one; the built-in Admin roles are not affected.
3. The effective permissions report (`GET /api/members/{userId}/permissions` and the member's permissions page) names the source of each grant, and shows an implicit grant as coming from the parent scope's members ("Members of Acme").
4. Cost: a check at a scope with an implicit role adds at most one query cold and none warm; the existing query-count tests keep their numbers for scopes without one.

### Requirement 4: Entering and listing scopes

1. A person who holds S's implicit role may enter S (they have a grant counted there; no change to the entry rule's meaning).
2. The children list and the search include the scopes a person can open through an implicit role, with the other scopes they can open. The tree (`/auth/me/scopes`) shows them when their parent is expanded (it loads branches through the children list), not all at sign-in.
3. The children list is paged and searched in the database: a fixed number of queries whatever the number of children (tested with about 10,000 children, some private, some with an implicit role).
4. People who may manage below the parent still see every child, private ones included.

### Requirement 5: Members and grants

1. The members list of a scope shows explicit memberships only (D4).
2. Granting an explicit role at S to a person who holds S's implicit role but has no membership there creates their Active membership at S in the same transaction, under the parent membership that qualifies them (D5). The grant's other rules (`RoleGrantPolicy`) are unchanged.
3. A person with neither a membership at S nor the implicit role is still refused with `409 NOT_A_MEMBER`.
4. When the person had a membership at S that ended (removed or left), the grant reactivates that membership instead of creating a second one.
5. Removing someone from S (or their leaving) ends their explicit membership and roles there; while S has an implicit role and they qualify at the parent, they keep the implicit role, as in Jira, where a Limited or Open project cannot shut out one member of the site. The members page says so when it removes such a person.

### Requirement 6: Project Tracker's workspace page and the testing manual (D8)

1. The workspace page has an **Organization members' role** choice: none, or one of the roles assignable to workspaces that the person may grant. It shows the current choice to everyone who can enter the workspace, and lets those who may change it change it.
2. The member's effective permissions page shows implicit grants with their source.
3. TESTING.md gets a part that walks through the worked example above.
4. An e2e test covers a private workspace, one with a viewer role and one with an editor role, for an organization member without a membership.

### Requirement 7: Tests, cost and docs

1. Framework integration tests on the host's `team` level cover every row and bullet of the worked example, the refusals of Requirement 1, the creation of a membership by a grant (Requirement 5) and the next-request rule (Requirement 2.4).
2. Query-count tests: a check at a team with an implicit role (cold and warm), and the children list with about 10,000 teams.
3. ARCHITECTURE.md's Scoped Access section describes implicit roles; the API reference lists the endpoint and its error codes.
4. Every suite passes, e2e included.

## Out of scope

- Groups (later, brief section 4).
- Project Tracker's projects, keys and Private/Limited/Open names (GU-113).
- Queries of the app's data across the scopes a person can open (GU-113, GU-92).
- Anonymous or public access (Jira's "anyone on the web").
