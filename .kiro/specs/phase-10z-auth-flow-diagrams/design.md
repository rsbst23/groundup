# Design: Auth flow reference diagrams (GU-84)

Requirements: `requirements.md` (D1 to D7).

## 1. The document's layout

`docs/auth-flows.md`:

```
# Sign-in and onboarding flows
  Who this is for; how to read a diagram (the participants, the tables, Proved by)
  Contents
## The sign-in callback                       (decision diagram, §3)
## Standard organizations                     (PR 1)
### First run: the setup wizard
### Simple sign-up into the default tenant
### Sign-up that creates an organization
### Creating another organization
### Signing in
### Signing in on an organization's own address
### A System Admin's sign-in
### Accepting an invitation
### Joining through a join link
### Signing in again after the session limit
## Enterprise organizations                   (PR 2)
### Creating an enterprise organization
### The first admin
### Signing in on the organization's address
### Inviting someone into an enterprise organization
### One person, two accounts
### Someone leaves the company
## During a session                           (PR 2)
### Switching organizations
### Each tab in its own scope
### Leaving, and being removed
### Token refresh
### Signing out
```

Headings are plain words (no codes or punctuation), so GitHub's anchors are predictable (`#signing-in`) and ARCHITECTURE.md can link them.

## 2. One flow

````markdown
### Accepting an invitation

An admin sent an invitation; the invitee opens its link. ...

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant App
    participant API
    participant KC as Keycloak
    participant DB as Database
    P->>App: opens /invite/{token}
    App->>API: POST /auth/invitations/lookup
    API->>DB: invitation by token hash
    API-->>App: organization, email, status
    ...
```

**Written**

| Row | Change |
|---|---|
| `Invitation` | Pending → Accepted |
| `UserTenant` | Active membership |

**Errors**

| Code | The person sees | Why |
|---|---|---|
| `INVITATION_EMAIL_MISMATCH` | ... | ... |

**Proved by:** `InvitationAcceptanceTests.Accept_NewUser_CreatesMembershipWithRole`, `InvitationAcceptanceTests.Accept_WrongAccount_Refused`; e2e `scoped-access.spec.ts` "7.3 Bob joins"; TESTING.md 5.4.
````

**Conventions:**
- **Participants:** `actor P as Person`, `participant App`, `participant API`, `participant KC as Keycloak` (the realm is named in a note when it is an organization's: "realm acme"), `participant Co as Company sign-in`, `participant DB as Database`. Only the ones a flow uses appear.
- **Pages** are notes over the person: `Note over P: Session page, Sign up and create it`. Project Tracker's pages are the example; the endpoints are GroundUp's, the same for every app.
- **Decisions** are `alt` and `opt` blocks with the condition in words ("one membership", "several"). The callback's own checks are not repeated: a flow shows `API->>API: callback checks (see The sign-in callback)`.
- **Database** messages say what is read or written in words (`creates tenant, user, membership, TenantAdmin role`), not SQL.
- **Size:** at most about 25 messages; a longer flow is split into two diagrams under the same heading (for example "the link" and "the callback").
- **Written** names entities by their class (`Tenant`, `User`, `UserTenant`, `UserRole`, `Invitation`, `JoinLink`, `AuthFlowState`); "nothing" is a valid row.
- **Errors** lists the codes the flow ends with, not every 500.
- **Characters:** no `;` or `#` in a sequence diagram's message text (Mermaid reads them as a line break and an entity); a flowchart label with `{`, `(` or `|` is quoted.

**Proved by** (one line per flow, checked by §5):
- a .NET test: `` `Class.Method` ``, the class's file name without `.cs`; a `[Theory]` is named by its method;
- an e2e test: `` e2e `file.spec.ts` "title" `` with the test's full title as written in the file;
- a manual part: `TESTING.md 5.4` (the web guide, `apps/ProjectTracker/ProjectTracker.Web/TESTING.md`), a `###` heading's number;
- a flow with no test: a line starting `No test:` with the reason.

## 3. The sign-in callback

From `AuthFlowService.HandleCallbackAsync` and `HandleProviderErrorAsync` (the code exchange, PKCE and nonce checks are in the handlers' shared sign-in step):

```mermaid
flowchart TD
    A["GET /auth/callback?code&state"] --> E{"error= from Keycloak?"}
    E -- yes --> E1["mark the flow failed (only with the matching state cookie, while pending)<br/>IDP_ERROR"]
    E -- no --> C{"AuthState cookie present and equal to state?"}
    C -- no --> C1["CSRF_STATE_MISMATCH 403"]
    C -- yes --> S{"flow state found?"}
    S -- no --> S1["STATE_NOT_FOUND 404 (JSON)"]
    S -- yes --> U{"its status"}
    U -- consumed --> U1["FLOW_ALREADY_CONSUMED 410"]
    U -- "expired, or past ExpiresAt" --> U2["FLOW_EXPIRED 400"]
    U -- failed --> U3["FLOW_FAILED 400"]
    U -- pending --> K["consume it (Pending → Consumed, once; a race loses with FLOW_ALREADY_CONSUMED)<br/>clear the AuthState cookie"]
    K --> H{"handler for its FlowType"}
    H -- none --> H1["NO_HANDLER 500"]
    H -- found --> X["exchange the code (PKCE), check the nonce, find or create the user"]
    X --> F["the flow's own work: Login, SimpleSignup, NewOrganization, Invitation, JoinLink, SystemLogin"]
    F --> R{"return URL on the flow state?"}
    E1 --> R
    C1 --> R
    U1 --> R
    U2 --> R
    U3 --> R
    H1 --> R
    R -- yes --> R1["302 to it, with result=signed_in | tenant_picker | no_tenant, or error=CODE"]
    R -- no --> R2["JSON: token, or the error"]
```

The diagram is checked against the code while writing; where it and the code disagree, the code wins (Requirement 1.5). Below it, a table of the handlers (`FlowType`, handler class, started by which endpoint) and the security properties in one line each (state cookie binding, single use, PKCE, nonce, the return URL read from the state only).

## 4. The flows and their proof

Classes are in `tests/GroundUp.Tests.Integration/Auth/` unless noted; the methods are chosen while writing each flow.

| Flow | Integration | e2e, TESTING.md |
|---|---|---|
| Setup wizard | `Setup/SetupWizardIntegrationTests`, `Setup/FirstAdminIdempotencyIntegrationTests` | Part 4 |
| Simple sign-up | `SimpleSignupFlowTests`, `DefaultTenantFlowTests` | 3.5 |
| Sign-up creating an organization | `NewOrganizationFlowTests`, `SimpleSignupFlowTests` (the 30-minute window) | 3.1 |
| Another organization | `CreateOrganizationTests`, `TenantlessSessionTests` | 3.3, 3.9 |
| Signing in | `LoginFlowTests`, `PendingSelectionTests`, `TenantlessSessionTests` | 3.2, 3.3, 3.8 |
| An organization's own address | `HostTokenReconciliationIntegrationTests` | e2e `addresses.spec.ts`; 11.5 |
| System Admin | `SystemOnAnOrganizationsHostTests` | 11.6 |
| Invitation | `InvitationAcceptanceTests` | 5.3 to 5.7 |
| Join link | `JoinLinkTests` | 5.8, 5.9 |
| Signing in again | `ReauthenticationTests`, `SessionPolicyIntegrationTests` | 3.10 |
| Enterprise creation | `Enterprise/EnterpriseOrganizationsApiTests` | e2e `enterprise.spec.ts` 16.1, 16B.1; 16.1 |
| First admin | `Enterprise/FirstAdminSignInTests` | e2e 16.6, 16B.2; 16.2 |
| The organization's address | `EnterpriseHostSignInTests` | e2e 16.7, 16B.4, 16B.6; 16.5, 16.6, 16.7 |
| Enterprise invitation | `Enterprise/EnterpriseInvitationsTests` | e2e 16.8 |
| Two accounts | `EnterpriseHostSignInTests` | e2e 16B.5; 16.8 |
| Leaves the company | none (GroundUp is not told) | e2e 16B.7; 16.9 |
| Switching | `MyTenantsTests`, `HostTokenReconciliationIntegrationTests` | 3.3 |
| Each tab | `ScopeSessionTests`, `RequestScopeApiTests` | e2e `scope-per-tab.spec.ts`; Part 8 |
| Leaving, removed | `LeaveTenantTests`, `TokenRevocationIntegrationTests` | 3.6, 10.9 |
| Token refresh | `TokenRefreshIntegrationTests` | none |
| Signing out | `TenantlessSessionTests`, `EnterpriseHostSignInTests` | 3.2 |

A flow with no test that proves a step it draws is a gap: it is noted in the PR, and either a test is added in the same PR (small) or a Jira story is opened.

## 5. The reference check

`tests/GroundUp.Tests.Unit/Architecture/AuthFlowsDocTests.cs`, finding the repository root by `groundup.sln` as `ClaimReadRulesTests` does.

- **Sections:** the `###` headings under the three flow sections (`## Standard organizations`, `## Enterprise organizations`, `## During a session`).
- `EveryFlow_NamesItsProof`: each section has a `**Proved by:**` line or a `No test:` line.
- `DotNetReferences_Exist`: each `` `Class.Method` `` on a Proved by line; a file `Class.cs` under `tests/` or `apps/` (not `bin`, `obj` or `node_modules`) contains `Method(` after a `[Fact]` or `[Theory]` (a simple text check: the method name followed by `(`, in the file of that name).
- `E2eReferences_Exist`: each `` e2e `file.spec.ts` "title" ``; the file is under `apps/ProjectTracker/ProjectTracker.Web/e2e/` and contains the title as a test's title (in `'`, `"` or `` ` `` quotes; an escaped `\'` in the file counts as `'`).
- `TestingReferences_Exist`: each `TESTING.md n.m` (or `Part n`); the web guide has a heading `### n.m` (or `## Part n:`).
- `ArchitectureLinks_PointAtHeadings`: each `docs/auth-flows.md#anchor` link in ARCHITECTURE.md and `docs/enterprise-admin-guide.md` matches a heading of the document (GitHub's anchor: lower case, spaces to `-`, punctuation other than `-` dropped).
- Failures list every broken reference with its section, so one run shows them all.
- A class name found in more than one file (the GroundUp and Project Tracker test projects) passes when any of them has the method.
- **Unit tests of the parser itself** are not needed: the facts run on the real document; a broken parser shows up as a failure there, or as a count of references that is zero (`DotNetReferences_Exist` also asserts at least one reference was found).

## 6. Cleanup

- `FlowType`: remove `EnterpriseFirstAdmin = 3`, `EnterpriseSsoAutoJoin = 4` and `TokenRefresh = 6`; the others keep their explicit numbers (stored as `int`, no migration; no row ever held 3, 4 or 6, since nothing created those flows). The enum's summary says the numbers are stored and are never reused.
- `AuthFlowStateCleanupSweeperTests` uses `FlowType.Login`.
- `.kiro/specs/phase-10-cleanup/auth-flows-design.md` is deleted; `issues.md` in the same folder stays. Only finished specs mention the old file (phase 10c); they stay as they are, as history.

## 7. Links

- ARCHITECTURE.md: one line at the top of "Sessions (Administrator Notes)", "Email Verification", "Members, Invitations and Join Links" and "Enterprise Organizations" (PR 2 for the last): `Diagrams: [docs/auth-flows.md](docs/auth-flows.md#...)`.
- `docs/enterprise-admin-guide.md` (PR 2): a line under its introduction linking the enterprise flows.
- The document links back to ARCHITECTURE.md's sections for the rules behind each flow, instead of repeating them.

## 8. The PRs

- **PR 1:** the document's frame, the callback, the ten standard flows (§4, first ten rows), the reference check, the `FlowType` cleanup, the old file deleted, ARCHITECTURE.md links for the standard sections.
- **PR 2:** the enterprise and during-a-session flows, the last links. The reference check already covers them.

## Out of scope

Native and Bearer clients, API keys (GU-79, GU-80); social login; rendering the diagrams outside GitHub (any Mermaid viewer works).
