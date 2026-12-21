# Sign-in and Onboarding Flows

Every way a person signs up, signs in, joins an organization and leaves one, drawn from the code as it is. For a developer building on GroundUp, or someone reviewing its security. The rules behind each flow (settings, limits, why) are in [ARCHITECTURE.md](../ARCHITECTURE.md); this document shows the order of events.

## How to Read This

**Participants**, the same in every diagram (a diagram shows only the ones it uses):

| Name | What it is |
|---|---|
| Person | Someone in a browser |
| App | The client: a web app built on GroundUp. The pages named are Project Tracker's (`apps/ProjectTracker/ProjectTracker.Web`), the example app |
| API | GroundUp, running inside the consuming application's API. The endpoints are the same for every app |
| Keycloak | The identity provider: the shared realm, or an enterprise organization's own realm (named in a note) |
| Company sign-in | An enterprise's own identity provider (Entra ID, Okta), connected to its organization's realm |
| Database | The application's database, where GroundUp keeps users, organizations and sign-in state |

**Each flow** has a diagram, then:
- **Written:** the rows created or changed, by entity (`User`, `Tenant`, `Membership`, `UserRole`, `Invitation`, `JoinLink`, `AuthFlowState`).
- **Errors:** the error codes the flow can end with, what the person sees, and why.
- **Proved by:** the tests that prove it, and the part of the web app's manual guide (`apps/ProjectTracker/ProjectTracker.Web/TESTING.md`) that walks it by hand. A unit test (`AuthFlowsDocTests`) fails when a named test or part no longer exists.

Every sign-in goes through Keycloak and back to `GET /auth/callback`; [The Sign-in Callback](#the-sign-in-callback) shows that part once, and the flows refer to it.

## Contents

- [The Sign-in Callback](#the-sign-in-callback)
- [Standard Organizations](#standard-organizations) (the shared realm)
  - [First Run: the Setup Wizard](#first-run-the-setup-wizard)
  - [Simple Sign-up into the Default Tenant](#simple-sign-up-into-the-default-tenant)
  - [Sign-up That Creates an Organization](#sign-up-that-creates-an-organization)
  - [Creating Another Organization](#creating-another-organization)
  - [Accepting an Invitation](#accepting-an-invitation)
  - [Joining Through a Join Link](#joining-through-a-join-link)
  - [Signing In](#signing-in)
  - [Signing In on an Organization's Own Address](#signing-in-on-an-organizations-own-address)
  - [A System Admin's Sign-in](#a-system-admins-sign-in)
  - [Signing In Again After the Session Limit](#signing-in-again-after-the-session-limit)
- [Enterprise Organizations](#enterprise-organizations) (their own realm)
  - [Creating an Enterprise Organization](#creating-an-enterprise-organization)
  - [The First Admin](#the-first-admin)
  - [Signing In on the Organization's Address](#signing-in-on-the-organizations-address)
  - [Inviting Someone into an Enterprise Organization](#inviting-someone-into-an-enterprise-organization)
  - [One Person, Two Accounts](#one-person-two-accounts)
  - [Someone Leaves the Company](#someone-leaves-the-company)
- [During a Session](#during-a-session)
  - [Switching Organizations](#switching-organizations)
  - [Each Tab in Its Own Scope](#each-tab-in-its-own-scope)
  - [Leaving, and Being Removed](#leaving-and-being-removed)
  - [Token Refresh](#token-refresh)
  - [Signing Out](#signing-out)

## The Sign-in Callback

**Starting.** Every sign-in starts with a `POST` that returns the address to send the browser to. The API saves the sign-in's state and binds it to the browser with the `AuthState` cookie, then pushes the request to Keycloak (pushed authorization, PAR), so the address carries only a reference.

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant App
    participant API
    participant KC as Keycloak
    participant DB as Database
    P->>App: clicks Sign in, Sign up, or accepts an invitation
    App->>API: POST /auth/login, /auth/signup, /auth/invitations/accept or /auth/join-links/join
    API->>API: return URL must be a path on this site
    API->>KC: push the request (PKCE challenge, nonce, max_age, redirect to /auth/callback)
    KC-->>API: request_uri
    API->>DB: AuthFlowState (Pending, 30 minutes)
    API-->>App: redirectUrl, Set-Cookie AuthState
    App->>KC: browser goes to the redirectUrl
    Note over P,KC: Keycloak's sign-in or registration page, or the company's sign-in
    KC->>API: browser comes back: GET /auth/callback with code and state
```

**The callback** (`AuthFlowService.HandleCallbackAsync`, or `HandleProviderErrorAsync` when Keycloak sent an error instead of a code):

```mermaid
flowchart TD
    A["GET /auth/callback"] --> M{"state, and a code or an error?"}
    M -- no --> M1["400 Missing code or state"]
    M -- "error from Keycloak" --> E{"AuthState cookie matches and the state is Pending?"}
    E -- yes --> E1["mark the state Failed, clear the cookie, IDP_ERROR"]
    E -- no --> E2["state left alone, IDP_ERROR"]
    M -- code --> C{"AuthState cookie present and equal to state?"}
    C -- no --> C1["CSRF_STATE_MISMATCH 403, the state is only read"]
    C -- yes --> S{"AuthFlowState found?"}
    S -- no --> S1["STATE_NOT_FOUND 404, always JSON"]
    S -- yes --> U{"its status"}
    U -- Consumed --> U1["FLOW_ALREADY_CONSUMED 410"]
    U -- "Expired, or past ExpiresAt" --> U2["FLOW_EXPIRED 400"]
    U -- Failed --> U3["FLOW_FAILED 400"]
    U -- Pending --> K["consume it, Pending to Consumed, once. Losing a race: FLOW_ALREADY_CONSUMED. Clear the cookie"]
    K --> H{"a handler for its FlowType?"}
    H -- no --> H1["mark Failed, NO_HANDLER 500"]
    H -- yes --> X["the handler: exchange the code with the PKCE verifier, validate the ID token and its nonce, read the user's details"]
    X --> F["the flow's own work, then the session token in the AuthToken cookie"]
    E1 --> R{"a return URL on the state?"}
    E2 --> R
    C1 --> R
    U1 --> R
    U2 --> R
    U3 --> R
    H1 --> R
    F --> R
    R -- yes --> R1["302 to it, with result=signed_in, tenant_picker or no_tenant, or error=CODE"]
    R -- no --> R2["JSON: the token or the tenant list, or the error"]
```

**The handlers**, one per `FlowType` (the number is stored in `AuthFlowStates.FlowType`):

| `FlowType` | Handler | Started by |
|---|---|---|
| `NewOrganization` (0) | `NewOrganizationFlowHandler` | `POST /auth/signup` with an organization name |
| `Invitation` (1) | `InvitationFlowHandler` | `POST /auth/invitations/accept` |
| `JoinLink` (2) | `JoinLinkFlowHandler` | `POST /auth/join-links/join` |
| `Login` (5) | `LoginFlowHandler` | `POST /auth/login` |
| `SimpleSignup` (7) | `SimpleSignupFlowHandler` | `POST /auth/signup` with no name |
| `SystemLogin` (8) | `SystemLoginFlowHandler` | `POST /auth/login?system=true` |

On an enterprise organization's host only `Login` and `Invitation` start; the others answer 404.

**Errors in the handlers' shared step:** `CODE_EXCHANGE_FAILED` (Keycloak refused the code), `NONCE_MISMATCH` and `ID_TOKEN_INVALID` (the ID token's signature, issuer, audience, expiry or nonce), `USERINFO_FAILED`, `TOKEN_GENERATION_FAILED`. Each marks the state Failed.

**What protects it:**
- **Browser binding:** the state is accepted only with the `AuthState` cookie that the same browser got when the sign-in started (HttpOnly, SameSite Lax, host only, 30 minutes).
- **Single use:** consuming the state is one database update from Pending; a second callback with the same state gets `FLOW_ALREADY_CONSUMED`.
- **PKCE** (S256): the code is useless without the verifier, which never leaves the API.
- **Nonce:** the ID token must carry the nonce saved with the state.
- **Pushed request:** the sign-in's parameters go to Keycloak server to server; the browser's address carries only `request_uri`.
- **The return URL** comes from the saved state, never from the callback's address, and was checked when the sign-in started (`400 INVALID_RETURN_URL`).
- **A Keycloak error** ends a sign-in only for the browser that started it, so a state token alone cannot fail someone else's.

**Proved by:** `AuthFlowServiceTests.HandleCallbackAsync_MissingStateCookie_ReturnsCsrfMismatchWith403`, `AuthFlowServiceTests.HandleCallbackAsync_ValidCookieButUnknownStateToken_ReturnsStateNotFoundWith404`, `AuthFlowServiceTests.HandleCallbackAsync_StateNoLongerUsable_ErrorCarriesTheReturnUrl`, `AuthFlowServiceTests.HandleCallbackAsync_NoHandlerRegistered_ReturnsNoHandlerError`, `AuthFlowServiceTests.HandleCallbackAsync_SuccessfulConsumption_ClearsStateCookie`, `AuthFlowServiceTests.HandleProviderErrorAsync_CookieDoesNotMatch_StateLeftAlone`, `NewOrganizationFlowHandlerTests.HandleCallbackAsync_CodeExchangeReturnsNull_ReturnsCodeExchangeFailedError`, `NewOrganizationFlowHandlerTests.HandleCallbackAsync_NonceMismatch_ReturnsNonceMismatchError`, `SecurityControlsTests.Callback_WithMismatchedStateCookie_IsRejected`, `SecurityControlsTests.Callback_ConsumedState_Returns410Gone`, `SecurityControlsTests.Callback_NonceMismatch_ReturnsError`, `CallbackReturnUrlTests.Callback_LoginWithReturnUrl_RedirectsSignedInAndSetsTheCookie`, `CallbackReturnUrlTests.Callback_WithoutReturnUrl_AnswersJsonAsBefore`, `CallbackReturnUrlTests.Callback_ProviderErrorWithReturnUrl_RedirectsAndFailsTheState`, `CallbackReturnUrlTests.Login_InvalidReturnUrl_RefusedWithoutAFlowState`, `PushedAuthorizationFlowTests.Login_PushesTheRequest_AndTheUrlCarriesOnlyTheReference`; TESTING.md 2.1, 2.2, 2.3, 2.4.

## Standard Organizations

Organizations in the shared realm. They are reached on the app's address, or on their own address (`{slug}.example.com`), which only changes which organization a sign-in lands in. A person has one account in the shared realm for all of them.

### First Run: the Setup Wizard

Whoever installs the application runs the wizard once, before anyone can sign in. Project Tracker's `scripts/dev-setup.ps1` runs it through the API (the browser pages are GU-88). Rules: [ARCHITECTURE.md](../ARCHITECTURE.md), and the API guide's Part 1.

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant API
    participant KC as Keycloak
    participant DB as Database
    Note over P,API: until setup completes, every other address redirects to /setup (302), or 503 for JSON
    P->>API: GET /setup (public, 404 once setup is complete)
    Note over P,API: every step sends Authorization Bearer with GroundUp:BootstrapAdminToken, rate-limited per IP
    P->>API: POST /setup/app-identity (name, default domain)
    API->>DB: settings
    P->>API: POST /setup/identity-provider (Keycloak addresses, shared realm, app client)
    API->>DB: settings
    P->>API: POST /setup/keycloak-bootstrap (Keycloak admin credentials)
    API->>KC: the admin, app and provisioning clients, signing in with the API's keys
    API->>DB: client ids, client keys
    P->>API: POST /setup/first-admin (email, name, password)
    API->>DB: SetupTransactionLog keycloak-pending
    API->>KC: create the user in the shared realm
    API->>DB: SetupTransactionLog db-pending
    API->>DB: User, Membership at System, System Admin role (one transaction)
    API->>DB: SetupTransactionLog completed
    P->>API: POST /setup/complete
    API->>DB: BootstrapState completed
    Note over P,API: the System Admin now signs in (A System Admin's Sign-in)
```

Each step can be repeated with the same values (idempotent); a step before its predecessor answers `412`. A first admin left at `db-pending` (Keycloak user made, database not) is finished by `POST /setup/recover/{id}`.

**Written**

| Row | Change |
|---|---|
| `SettingValue` | application identity, identity provider, client ids (System level) |
| `ClientKey` | the API's signing keys for the three clients |
| `User`, `Membership`, `UserRole` | the first System Admin, a member at System |
| `SetupTransactionLog` | the first admin's progress, for recovery |
| `BootstrapState` | setup complete; the wizard's endpoints close |

**Errors**

| Code | Why |
|---|---|
| `401` | no or wrong bootstrap token |
| `412 precondition_step_missing` | a step before the one it needs |
| `409 conflict` | a different System Admin, or another Keycloak user with that email, exists already; or setup is already complete |
| `502 keycloak_error`, `400` Keycloak credentials rejected | Keycloak refused or failed |

**Proved by:** `SetupWizardIntegrationTests.HappyPath_AllStepsInOrder_StatusReflectsProgress`, `SetupWizardIntegrationTests.SetupEndpoint_InvalidToken_Returns401`, `SetupStepOrderingTests.CompleteSetup_BeforeAllStepsDone_Returns412`, `KeycloakSetupBootstrapTests.KeycloakBootstrap_ConfiguresAllThreeClients_AndTheApiSignsInAsEach`, `FirstAdminIdempotencyIntegrationTests.CreateFirstAdmin_ReRunWithSameEmailAndDisplayName_Returns200WithSameUserId`, `FirstAdminIdempotencyIntegrationTests.CreateFirstAdmin_DifferentEmailWhenAdminExists_Returns409`, `SetupRecoveryIntegrationTests.Recover_DbPendingEntry_ReturnsOkWithRecoveredTrue`, `BootstrapConcurrencyTests.CompleteSetupAsync_MultipleConcurrentCalls_ExactlyOneWinsViaXmin`, `BootstrapModeIntegrationTests.Request_NonAllowedPath_WithJsonAcceptHeader_InSetupMode_Returns503`, and every e2e run, which starts from `dev-setup.ps1`; TESTING.md Part 4 (by `dev-setup.ps1` until the pages exist).

### Simple Sign-up into the Default Tenant

For an application with one shared organization: everyone who signs up joins it. It needs the System setting `auth.application.default-tenant-slug`.

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant App
    participant API
    participant KC as Keycloak
    participant DB as Database
    Note over P: Session page, Sign up without an organization
    App->>API: POST /auth/signup (no name)
    API-->>App: redirectUrl (SimpleSignup, Keycloak's registration form)
    P->>KC: registers
    KC->>API: GET /auth/callback (see The Sign-in Callback)
    API->>DB: find or create the User (a verified email claims a pending user)
    API->>DB: the default tenant, by auth.application.default-tenant-slug
    alt not a member
        API->>DB: Membership Active, the tenant's default role if it has one
    else left earlier
        API->>DB: the same Membership back to Active, the default role again
    else already a member
        Note over API: nothing changes
    end
    API-->>App: AuthToken cookie, back to the return URL with result=signed_in
    Note over P: Session page, current organization the default tenant
```

**Written**

| Row | Change |
|---|---|
| `User` | created, or a pending one claimed |
| `Membership` | Active in the default tenant (new, or the same row reactivated) |
| `UserRole` | the tenant's default role (`Tenant.DefaultRoleId`), source DefaultRole, if one is set |

**Errors**

| Code | The person sees | Why |
|---|---|---|
| `NO_DEFAULT_TENANT` | the error on the Session page | the setting is empty, or names no active tenant |
| `REAUTH_REQUIRED` | asked to sign in again | the Keycloak session is older than the tenant's absolute lifetime |

**Proved by:** `DefaultTenantFlowTests.Callback_SimpleSignup_NewUser_CreatesUserAndMembershipInDefaultTenant`, `DefaultTenantFlowTests.Callback_SimpleSignup_NewUser_GetsTheDefaultRole`, `DefaultTenantFlowTests.Callback_SimpleSignup_ExistingMember_DoesNotCreateDuplicateMembership`, `DefaultTenantFlowTests.Callback_SimpleSignup_UserPreviouslyLeftDefaultTenant_ReactivatesTheSameMembershipRow`, `SimpleSignupFlowTests.Callback_SimpleSignup_NoDefaultTenantConfigured_ReturnsNoDefaultTenantError`, `SimpleSignupFlowTests.Signup_NullOrganizationName_Returns200WithRedirectUrl`; TESTING.md 3.5.

### Sign-up That Creates an Organization

Someone new signs up and founds an organization in one go, becoming its Tenant Admin.

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant App
    participant API
    participant KC as Keycloak
    participant DB as Database
    Note over P: Session page, Organization name, Sign up and create it
    App->>API: POST /auth/signup with organizationName
    API->>DB: AuthFlowState NewOrganization, with the name, 30 minutes
    API-->>App: redirectUrl (Keycloak's registration form)
    P->>KC: registers
    opt Verify email is on in the realm
        KC-->>P: Keycloak holds the registration and emails a link
        P->>KC: opens the link in the same browser, within 30 minutes
    end
    KC->>API: GET /auth/callback (see The Sign-in Callback)
    API->>DB: find or create the User
    API->>DB: Tenant (slug from the name), Membership Active, TenantAdmin role (one transaction)
    API-->>App: AuthToken cookie for the new organization, result=signed_in
    Note over P: Session page, current organization the new one, role TenantAdmin
```

**Email verification.** With **Verify email** on, nothing is created until the person clicks the link in Keycloak's email, because the callback is not reached before then. Two cases end without the organization ([ARCHITECTURE.md, Email Verification](../ARCHITECTURE.md#email-verification-gu-74-gu-75)):
- more than 30 minutes (`FlowStateExpirationMinutes`, Keycloak's default Login timeout): `FLOW_EXPIRED`;
- the link opened in another browser: Keycloak verifies the email but has no registration there to finish, so the callback never comes.

Either way the account exists and is verified; the person signs in and creates the organization from the Session page ([Creating Another Organization](#creating-another-organization)).

**Written**

| Row | Change |
|---|---|
| `User` | created, or a pending one claimed |
| `Tenant` | standard, slug from the name (the next free one when taken or reserved) |
| `Membership`, `UserRole` | the founder, Active, with the built-in TenantAdmin role (source Provisioning) |

**Errors**

| Code | The person sees | Why |
|---|---|---|
| `FLOW_EXPIRED` | "The sign-in took too long (over 30 minutes)" | verification, or the registration, took longer than the window |
| `SLUG_COLLISION` (409) | the error | no free slug after the retries |
| `REAUTH_REQUIRED` | asked to sign in again | the Keycloak session is older than the System absolute lifetime |

**Proved by:** `NewOrganizationFlowTests.Callback_NewOrganization_HappyPath_CreatesFullTenantAndUser`, `NewOrganizationFlowTests.Callback_NewOrganization_SlugCollision_CreatesDisambiguatedSlug`, `NewOrganizationFlowTests.Callback_NewOrganization_CodeExchangeFailure_ReturnsErrorAndMarksFlowFailed`, `NewOrganizationFlowTests.Callback_NewOrganization_ReplayAttack_Returns410Gone`, `SimpleSignupFlowTests.Signup_WithOrganizationName_FlowStateAndCookieLast30Minutes`, `AuthFlowServiceTests.HandleCallbackAsync_ExpiredState_ReturnsFlowExpiredWith400`; TESTING.md 3.1.

### Creating Another Organization

A signed-in person creates an organization without going to Keycloak. It works from a session with no organization too, which is how someone whose sign-up could not finish creates theirs.

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant App
    participant API
    participant DB as Database
    Note over P: Session page, Create an organization
    App->>API: POST /auth/organizations with name (GroundUp session, CSRF token)
    API->>DB: Tenant, Membership Active, TenantAdmin role (one transaction)
    API-->>App: 201 id, name, slug
    Note over P: "Created", Switch to it. The session is unchanged
    P->>App: Switch to it
    App->>API: POST /auth/set-tenant (see Switching Organizations)
```

**Written:** as for [Sign-up That Creates an Organization](#sign-up-that-creates-an-organization), with the existing `User`.

**Errors**

| Code | Why |
|---|---|
| `400` | the name is empty, blank or over 200 characters |
| `401` | not signed in, or a Keycloak token instead of a GroundUp session |
| `409 SLUG_COLLISION` | no free slug |

**Proved by:** `CreateOrganizationTests.CreateOrganization_AuthenticatedUser_Returns201AndCreatesTenantMembershipAndAdminRole`, `CreateOrganizationTests.CreateOrganization_AuthenticatedUser_DoesNotChangeTheSession`, `CreateOrganizationTests.CreateOrganization_FromTenantlessSession_Returns201AndUserBecomesMember`, `CreateOrganizationTests.CreateOrganization_NamedLikeAReservedWord_GetsTheNextSlug`, `CreateOrganizationTests.CreateOrganization_BlankName_Returns400`, `CreateOrganizationTests.CreateOrganization_Unauthenticated_Returns401`; TESTING.md 3.3 and 3.9.

### Accepting an Invitation

An admin invites someone by email with a role; the invitee opens the link and signs in or registers. The invitation is the same for someone new and for someone with an account. Rules: [ARCHITECTURE.md, Members, Invitations and Join Links](../ARCHITECTURE.md#members-invitations-and-join-links-gu-68).

**Sending:**

```mermaid
sequenceDiagram
    autonumber
    actor A as Admin
    participant App
    participant API
    participant DB as Database
    Note over A: Invitations page, Invite, emails and a role
    App->>API: POST /api/invitations (or /bulk)
    API->>API: auth.invitations.create, and the right to grant the role
    API->>DB: User (the person with that email in the realm, or a pending one), Membership Pending, UserRole (source Invitation), Invitation Pending with the token's hash (one transaction)
    API->>API: IInvitationEmailSender sends the link (in Development, the log and Project Tracker's Mailbox)
    API-->>App: 201 the invitation and its accept link, returned once (Copy link)
```

**Accepting:**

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
    API-->>App: usable, organization, role (or the reason it is not)
    Note over P: Invitation page, Join My Test Org as Member, Accept invitation
    App->>API: POST /auth/invitations/accept
    API->>API: no account for the email: registration, email filled in. A session for another email: forced sign-in
    API-->>App: redirectUrl (Invitation)
    P->>KC: registers, or signs in
    KC->>API: GET /auth/callback (see The Sign-in Callback)
    API->>DB: the invitation again: still Pending, this organization's realm
    API->>API: the signed-in email is the invited one (verified too, with auth.invitations.require-verified-email)
    API->>DB: claim the pending User, or merge it into the signed-in one
    alt already an Active member
        API->>DB: Invitation Accepted, no role changes
    else not yet an Active member
        API->>API: the inviter may still grant the role
        API->>DB: Invitation Accepted and Membership Active (one transaction, once)
    end
    API-->>App: AuthToken cookie for the organization, result=signed_in (alreadyMember=true)
    Note over P: Invitation page, You joined My Test Org
```

**Written**

| Row | Change |
|---|---|
| `Invitation` | Pending, then Accepted |
| `User` | the pending one claimed (linked to the Keycloak account), or merged into the existing user (`MergedIntoUserId`, kept for audit) |
| `Membership` | Pending, then Active |
| `UserRole` | the invitation's role, written when sent, counted once the membership is Active |

**Errors**

| Code | The person sees | Why |
|---|---|---|
| `INVITATION_NO_LONGER_VALID` (410) | the invitation page's reason | revoked or expired, before or during the sign-in |
| `INVITATION_NO_LONGER_VALID` (403) | ask for a new one | the inviter may no longer grant the role |
| `INVITATION_ALREADY_USED` (410) | already used | accepted before |
| `INVITATION_WRONG_ORGANIZATION` (403) | for a different organization | opened on another organization's address |
| `INVITATION_EMAIL_MISMATCH` (403) | sent to another email, Sign in as someone else | signed in with another account; the invitation stays Pending |
| `EMAIL_NOT_VERIFIED` (403) | verify the email first | `auth.invitations.require-verified-email` is on |
| `WRONG_REALM` (400) | open the link again | the sign-in went through another organization's realm |
| `INVITATION_URL_NOT_CONFIGURED` (422), `ALREADY_MEMBER`, `INVITATION_PENDING` (409) | to the admin, when sending | no accept page set; the person is a member or invited already |

**Proved by:** `InvitationsApiTests.Create_NewEmail_CreatesPendingUserMembershipAndRole_AndEmailsTheLink`, `InvitationsApiTests.Create_EmailOfAnExistingNonMember_AttachesToThatUser`, `InvitationsApiTests.Create_SecondInvitationForTheSameEmail_ConflictInvitationPending`, `InvitationAcceptanceTests.Lookup_UsableInvitation_ShowsOrganizationAndRole`, `InvitationAcceptanceTests.Accept_NoSessionAndNoAccount_OpensRegistrationWithTheEmailFilledIn`, `InvitationAcceptanceTests.Accept_SessionForAnotherEmail_ForcesSignIn`, `InvitationAcceptanceTests.Accept_OnAnotherOrganizationsHost_Forbidden`, `InvitationAcceptanceTests.Callback_NewInvitee_ClaimsThePendingUserActivatesTheMembershipAndSignsIn`, `InvitationAcceptanceTests.Callback_ExistingUserWithAnotherRecord_MergesThePendingUser`, `InvitationAcceptanceTests.Callback_AlreadyActiveMember_SignsInWithoutRoleChangesAndClosesTheInvitation`, `InvitationAcceptanceTests.Callback_DifferentEmail_RefusedAndTheInvitationStaysPending`, `InvitationAcceptanceTests.Callback_InvitationExpiredDuringSignIn_Gone`, `InvitationAcceptanceTests.Callback_CreatorMayNoLongerGrantTheRole_RefusedAndTheInvitationStaysPending`, `InvitationAcceptanceTests.Callback_ConcurrentAcceptances_AcceptExactlyOnce`, `InvitationFlowHandlerTests.Callback_VerificationRequiredAndEmailUnverified_Refused`, `FirstAdminSignInTests.Callback_ThroughTheSharedRealm_Refused`; TESTING.md 5.3, 5.4, 5.5, 5.6 and 5.7.

### Joining Through a Join Link

An admin creates a link with a role, an optional expiry and an optional maximum number of uses, and shares it; anyone with it can join. Not for enterprise organizations (`422 ENTERPRISE_NOT_SUPPORTED`).

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant App
    participant API
    participant KC as Keycloak
    participant DB as Database
    Note over P: an admin made the link (POST /api/join-links, the token returned once)
    P->>App: opens /join/{token}
    App->>API: POST /auth/join-links/lookup
    API-->>App: usable, organization, role (or revoked, expired, used_up)
    Note over P: Join link page, Join My Test Org as Member, Join
    App->>API: POST /auth/join-links/join
    API-->>App: redirectUrl (JoinLink, Keycloak's sign-in page, which links to registration)
    P->>KC: signs in or registers
    KC->>API: GET /auth/callback (see The Sign-in Callback)
    API->>DB: the link again: still Active
    API->>DB: find or create the User
    alt already an Active member
        Note over API: signed in, nothing counted or granted
    else new, former or pending member
        API->>API: the link's creator may still grant the role
        API->>DB: count the use (never past the maximum), Membership Active, UserRole (source JoinLink) (one transaction)
    end
    API-->>App: AuthToken cookie for the organization, result=signed_in
    Note over P: Join link page, You joined My Test Org
```

A pending member (invited, not yet accepted) who joins by link keeps the invitation's role too, and the invitation is closed.

**Written**

| Row | Change |
|---|---|
| `JoinLink` | one more use |
| `User` | created, or a pending one claimed |
| `Membership` | Active (new, or the same row reactivated) |
| `UserRole` | the link's role, source JoinLink |
| `Invitation` | a pending member's invitation, Accepted |

**Errors**

| Code | The person sees | Why |
|---|---|---|
| `JOIN_LINK_NO_LONGER_VALID` (410) | the join page's reason | revoked, expired or used up, before or during the sign-in |
| `JOIN_LINK_NO_LONGER_VALID` (403) | ask for a new one | the link's creator may no longer grant the role |
| `INVITATION_WRONG_ORGANIZATION` (403) | for a different organization | opened on another organization's address |
| `ENTERPRISE_NOT_SUPPORTED` (422) | to the admin | an enterprise organization |

**Proved by:** `JoinLinkTests.Create_ReturnsTheTokenOnce_AndStoresOnlyItsHash`, `JoinLinkTests.Create_EnterpriseTenant_Unprocessable`, `JoinLinkTests.Lookup_ReportsExpiredAndUsedUp`, `JoinLinkTests.Join_OpensTheSignInPageWithoutAnEmailHint`, `JoinLinkTests.Join_OnAnotherOrganizationsHost_Forbidden`, `JoinLinkTests.Callback_NewUser_JoinsActiveWithTheRoleAndCountsTheUse`, `JoinLinkTests.Callback_FormerMember_RejoinsThroughTheSameRow`, `JoinLinkTests.Callback_PendingMember_BecomesActiveKeepsTheInvitationRoleAndClosesTheInvitation`, `JoinLinkTests.Callback_AlreadyActiveMember_SignsInWithoutCountingOrGranting`, `JoinLinkTests.Callback_LinkRevokedDuringSignIn_Gone`, `JoinLinkTests.Callback_CreatorMayNoLongerGrantTheRole_RefusedWithoutJoining`, `JoinLinkTests.Callback_ConcurrentLastUse_NeverExceedsTheMaximum`; TESTING.md 5.8 and 5.9.

### Signing In

An existing person signs in on the app's address. Where they land depends on their memberships and on the System setting `auth.application.default-tenant-slug`. Enterprise organizations never appear: their members are accounts of the organization's own realm, not of the shared realm.

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant App
    participant API
    participant KC as Keycloak
    participant DB as Database
    Note over P: Sign in (top bar or Session page), from any page
    App->>API: POST /auth/login with returnUrl (the page)
    API-->>App: redirectUrl (Login, max_age the absolute lifetime)
    P->>KC: signs in, or Keycloak's session signs them in silently
    KC->>API: GET /auth/callback (see The Sign-in Callback)
    API->>DB: find or create the User, then the active memberships
    alt one organization
        API-->>App: AuthToken for it, result=signed_in
        Note over P: back on the page
    else several
        API-->>App: AuthToken with no organization, result=tenant_picker
        Note over P: the page, with Choose an organization open
        P->>App: picks one
        App->>API: POST /auth/set-tenant (see Switching Organizations)
    else none, and a default tenant is set
        API->>DB: Membership Active in the default tenant, its default role
        API-->>App: AuthToken for it, result=signed_in
    else none, and no default tenant
        API-->>App: AuthToken with no organization, result=no_tenant
        Note over P: Session page, You do not belong to any organization yet
    end
```

A session with no organization (`tid` absent) proves who the person is and nothing more: no roles, and organization endpoints answer `403 TENANT_REQUIRED`. It can create an organization, pick one, accept an invitation, or sign out.

**Written**

| Row | Change |
|---|---|
| `User` | created on a first sign-in, or a pending one claimed by a verified email |
| `Membership`, `UserRole` | only when joining the default tenant (new, or the same row reactivated, with the tenant's default role) |

**Errors**

| Code | The person sees | Why |
|---|---|---|
| `REAUTH_REQUIRED` (401) | Sign in again (see [Signing In Again After the Session Limit](#signing-in-again-after-the-session-limit)) | Keycloak's session is older than the absolute lifetime |
| `ACCESS_DENIED` (403) | the error | the default tenant setting names no active tenant |

**Proved by:** `LoginFlowTests.Callback_SingleMembership_RedirectsWithAuthCookieAndCorrectTid`, `LoginFlowTests.Callback_MultipleMemberships_ReturnsTenantListWithoutEnterpriseTenants`, `LoginFlowTests.Callback_ZeroMembershipsNoDefaultTenant_IssuesTenantlessSession`, `PendingSelectionTests.Callback_MultiMembership_WritesTenantlessGroundUpTokenInCookie_NotKeycloakToken`, `TenantlessSessionTests.Picker_CallbackCookieCanBeUsedToSetTenant`, `TenantlessSessionTests.Me_TenantlessSession_ReturnsIdentityWithNullTenantAndNoRoles`, `TenantlessSessionTests.TenantScopedEndpoint_TenantlessSession_Returns403TenantRequired`, `DefaultTenantFlowTests.Callback_Login_ZeroMemberships_AutoJoinsDefaultTenant`, `DefaultTenantFlowTests.Callback_Login_UserPreviouslyLeftDefaultTenant_ReactivatesTheSameMembershipRow`, `DefaultTenantFlowTests.Callback_Login_VerifiedEmailOfAPendingUser_ClaimsThatUser`, `DefaultTenantFlowTests.Callback_Login_UnverifiedEmailOfAPendingUser_CreatesANewUser`, `CallbackReturnUrlTests.Callback_NoMembershipsWithReturnUrl_RedirectsNoTenant`; TESTING.md 3.2, 3.3 and 3.8.

### Signing In on an Organization's Own Address

A standard organization can be opened on its own host, `{slug}.{auth.application.default-domain}`. The host names the organization, so a sign-in there lands in it, with no picker. The host also checks every request's session against it.

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant App
    participant API
    participant KC as Keycloak
    participant DB as Database
    P->>App: opens my-test-org.example.com/projects/GAM/issues
    Note over P: Sign in to open this page
    App->>API: POST /auth/login (the host names My Test Org)
    API-->>App: redirectUrl (Login, the shared realm, the host's own callback address)
    P->>KC: signs in, often silently
    KC->>API: GET my-test-org.example.com/auth/callback
    API->>DB: the person's active memberships
    alt a member of My Test Org
        API-->>App: AuthToken for My Test Org, result=signed_in
    else not a member
        API-->>App: ACCESS_DENIED (403), no session
    end
    Note over P,API: later requests on this host with a session for another organization
    App->>API: GET /api/... with a session for Second Org
    API-->>App: 409 TENANT_SWITCH_REQUIRED (a member here) or 403 (not a member)
```

On this host the organization's own pages and those of organizations under it open; others answer as if they did not exist. `/auth/*` is not checked against the host, so the person can always sign in, switch or sign out.

**Cookies.** With a default domain such as `example.com`, the `AuthToken` cookie is shared by the app's address and every organization's host. With a single-label domain such as `localhost` (development), each host keeps its own cookie, and the second sign-in is silent through Keycloak's session.

**Written:** nothing (the `User`, if it is a first sign-in).

**Errors**

| Code | The person sees | Why |
|---|---|---|
| `ACCESS_DENIED` (403) | the error | not a member of the host's organization |
| `TENANT_SWITCH_REQUIRED` (409) | switch to this organization | a session for another organization; `POST /auth/set-tenant` switches without signing in again |
| `403` | refused | a session for another organization, and the person is not a member of this one |
| `REAUTH_REQUIRED` (401) | Sign in again | a session for an enterprise organization, on this host |

**Proved by:** `LoginFlowTests.Callback_HostPinnedMember_RedirectsWithTokenScopedToHostTenant`, `LoginFlowTests.Callback_HostPinnedNonMember_Returns403Forbidden`, `HostTokenReconciliationIntegrationTests.Request_HostMatchesTokenTenant_ProceedsNormally`, `HostTokenReconciliationIntegrationTests.StandardMismatch_UserIsMember_Returns409TenantSwitchRequired`, `HostTokenReconciliationIntegrationTests.NonMemberMismatch_Returns403Forbidden`, `HostTokenReconciliationIntegrationTests.AuthPaths_AreExemptFromReconciliation_DespiteMismatch`, `HostTokenReconciliationIntegrationTests.StandardMismatch_UserCanSwitchViaSetTenant_WithoutReAuth`, `SystemOnAnOrganizationsHostTests.HostCheck_AChildOrganizationOnItsParentsHost_Passes`, `SystemOnAnOrganizationsHostTests.HostCheck_AnUnrelatedOrganizationOnTheHost_Refused`, `SecurityControlsTests.Callback_Login_CookieDomainAttribute_IsDotPrefixedDefaultDomain`; TESTING.md 11.5.

### A System Admin's Sign-in

System administration (System members, System settings, the sign-in keys) needs a session with no organization, for a System Admin. It goes through the shared realm on any host, an organization's included, so an organization's admin cannot reach System pages by signing in there.

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant App
    participant API
    participant KC as Keycloak
    participant DB as Database
    P->>App: opens /system/admin/members
    Note over P: Sign in as a System Admin
    App->>API: POST /auth/login?system=true with returnUrl
    API-->>App: redirectUrl (SystemLogin, the shared realm, the System lifetime)
    P->>KC: signs in
    KC->>API: GET /auth/callback (see The Sign-in Callback)
    API->>DB: the User, then is it a System Admin?
    alt a System Admin
        API-->>App: AuthToken with no organization, result=signed_in
        Note over P: System members, the top bar System
    else anyone else
        API-->>App: SYSTEM_ADMIN_REQUIRED (403), no session
    end
```

On an enterprise organization's host there is no System sign-in (`POST /auth/login?system=true` answers 404): the host signs in through the organization's realm only.

**Written:** nothing.

**Errors**

| Code | The person sees | Why |
|---|---|---|
| `SYSTEM_ADMIN_REQUIRED` (403) | the sign-in did not complete | signed in, but not a System Admin; no session is written |

**Proved by:** `SystemOnAnOrganizationsHostTests.Callback_SystemSignIn_ASystemAdmin_ASessionWithNoOrganization`, `SystemOnAnOrganizationsHostTests.Callback_SystemSignIn_SomeoneElse_RefusedWithoutASession`, `SystemOnAnOrganizationsHostTests.Login_System_OnAStandardOrganizationsHost_UsesTheSharedRealm`, `SystemOnAnOrganizationsHostTests.Login_OnAHostWhoseOrganizationHasARealm_GoesThroughThatRealm_AndTheSystemSignInIsNotThere`, `SystemOnAnOrganizationsHostTests.HostCheck_ASystemAdminAtSystem_OnAnOrganizationsHost_Passes`, `SystemOnAnOrganizationsHostTests.HostCheck_SomeoneElseAtSystem_Refused`; TESTING.md 11.6.

### Signing In Again After the Session Limit

A session lasts at most `auth.session.absolute-lifetime-minutes` (default 480) from the person's last real sign-in at Keycloak (`auth_time`), however active they are. Refreshing never extends it. Rules: [ARCHITECTURE.md, Sessions](../ARCHITECTURE.md#sessions-administrator-notes).

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant App
    participant API
    participant KC as Keycloak
    App->>API: POST /auth/refresh, /auth/set-tenant or /auth/set-scope
    API->>API: now minus auth_time past the organization's absolute lifetime
    API-->>App: 401 REAUTH_REQUIRED, no new token
    Note over App,API: any other request gets a plain 401 once the token expires, and no token outlives the limit
    Note over P: Sign in again
    App->>API: POST /auth/login?forceLogin=true with returnUrl
    API-->>App: redirectUrl (prompt=login)
    P->>KC: enters the password (no silent sign-in)
    KC->>API: GET /auth/callback with a new auth_time
    API-->>App: a new session, result=signed_in
```

Every sign-in also carries `max_age` (the absolute lifetime), so Keycloak asks for the password when its own session is older. If Keycloak still returns an `auth_time` past the limit, the callback refuses it (`REAUTH_REQUIRED`) and writes nothing. A silent sign-in within the limit keeps Keycloak's `auth_time`, so it does not restart the session. **Sign in and ask for my password** on the Session page starts the forced sign-in by choice.

**Written:** nothing.

**Errors**

| Code | The person sees | Why |
|---|---|---|
| `REAUTH_REQUIRED` (401) | Sign in again | the session reached its absolute lifetime (the organization's, which can only be shorter than System's) |

**Proved by:** `ReauthenticationTests.Callback_SilentLoginWithinLifetime_TokenKeepsIdentityProviderAuthTime`, `ReauthenticationTests.Callback_SilentLoginPastLifetime_Returns401ReauthRequiredAndNoCookie`, `ReauthenticationTests.Login_RedirectUrlCarriesMaxAgeAndNoPrompt`, `ReauthenticationTests.Login_ForceLogin_RedirectUrlCarriesPromptLogin`, `SessionPolicyIntegrationTests.Refresh_SessionPastAbsoluteLifetime_Returns401ReauthRequired`, `SessionPolicyIntegrationTests.SetTenant_TenantAbsoluteCapStricterThanSessionAge_Returns401ReauthRequired`, `TenantlessSessionTests.SetTenant_SessionPastAbsoluteLifetime_Returns401AndWritesNoCookie`; TESTING.md 3.10.

## Enterprise Organizations

An enterprise organization has its own Keycloak realm, reached only on its own address (`acme.example.com`), where its people sign in through the company's own sign-in system. Rules: [ARCHITECTURE.md, Enterprise Organizations](../ARCHITECTURE.md#enterprise-organizations-gu-69). For the customer's IT admin: [enterprise-admin-guide.md](enterprise-admin-guide.md).

### Creating an Enterprise Organization

A System Admin creates one, or, with `auth.enterprise.creation` = `verified-users`, any shared-realm account with a verified email (self-service). The creator names the first admin, who is invited; the creator does not become a member.

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant App
    participant API
    participant KC as Keycloak
    participant DB as Database
    Note over P: Session page, Create an enterprise organization (or System, Organizations)
    App->>API: GET /api/organizations/enterprise/creation
    API-->>App: allowed or why not, the address pattern
    App->>API: POST /api/organizations/enterprise (name, slug, firstAdminEmail)
    API->>API: who may create, and the limits (under a lock)
    API->>DB: Tenant Provisioning (inactive), realm org-{tenantId}
    API->>KC: as the provisioning client: create the realm, then its app client (redirect to the host's /auth/callback)
    API->>DB: the first admin: pending User of the realm, Membership Pending, TenantAdmin, Invitation FirstAdmin
    API->>DB: Tenant Active
    API->>API: email the link on the organization's host
    API-->>App: 201 the organization and firstAdminAcceptUrl (Copy link)
    opt instead, when a step fails
        API->>KC: undo, newest first (delete the realm)
        API->>DB: delete the rows
        API-->>App: the step's error, for example 502 IDP_ERROR
    end
```

What an undo cannot remove, `EnterpriseProvisioningSweeper` removes: a tenant still Provisioning after 10 minutes, with its realm. A Provisioning organization cannot be entered or reached by its host. The creator manages the first admin's invitation (read, resend, revoke, invite again) until a first admin joins.

**Written**

| Row | Change |
|---|---|
| `Tenant` | Enterprise, `RealmName` `org-{tenantId}`, Provisioning, then Active |
| Keycloak | the realm (registration open, email verification, brute-force protection, the session settings) and its app client |
| `User`, `Membership`, `UserRole`, `Invitation` | the first admin's: a pending user of the realm, Pending, TenantAdmin, `Kind` FirstAdmin |

**Errors**

| Code | Why |
|---|---|
| `SYSTEM_ADMIN_REQUIRED` (403), `EMAIL_NOT_VERIFIED` (403) | not allowed to create one |
| `ENTERPRISE_NOT_CONFIGURED`, `INVITATION_URL_NOT_CONFIGURED` (422) | no `auth.application.public-url`, no provisioning client, or no accept page |
| `ENTERPRISE_LIMIT_REACHED` (422) | `auth.enterprise.max-organizations`, or `max-per-creator` for a non-System-Admin |
| `SLUG_COLLISION` (409) | the slug is someone's host already |
| `IDP_ERROR` (502) | Keycloak failed; everything is undone |
| `400` | field errors |

**Proved by:** `EnterpriseOrganizationsApiTests.Create_SystemAdmin_201_WithTheOrganization_AndItsFirstAdminInvitedOnItsHost`, `EnterpriseOrganizationsApiTests.Create_SelfService_VerifiedEmail_Once_ThenTheirLimit`, `EnterpriseOrganizationsApiTests.Create_SelfService_UnverifiedEmail_403`, `EnterpriseOrganizationsApiTests.Create_NotASystemAdmin_SelfServiceOff_403SystemAdminRequired`, `EnterpriseOrganizationsApiTests.Create_DeploymentLimitReached_422_AndNothingWritten`, `EnterpriseOrganizationsApiTests.Create_SlugTaken_409`, `EnterpriseOrganizationsApiTests.Create_TwoAtOnceWithOneSlug_OneSucceeds_OneRealm`, `EnterpriseOrganizationsApiTests.Create_TheClientStepFails_502_AndNothingIsLeftBehind`, `EnterpriseOrganizationsApiTests.AnOrganizationBeingCreated_IsNotResolvedByItsHostOrAddress`, `EnterpriseOrganizationsApiTests.FirstAdminInvitation_TheSelfServiceCreator_ListsAndResendsIt_UntilAFirstAdminJoins`, `EnterpriseRealmMaintenanceTests.Sweeper_RemovesWhatIsOlderThanTheTimeout_AndChecksRealmsOncePerInterval`, `KeycloakProvisionerTests.CreateRealmAsync_HasEveryDefault`; e2e `enterprise.spec.ts` "16.1 Sam creates an enterprise organization"; e2e `enterprise.spec.ts` "16B.1 An ordinary person creates the organization from the Session page and copies its first admin's link"; TESTING.md 16.1 and 16.10.

### The First Admin

The first admin accepts on the organization's address and registers a password account in its realm. That closes the realm's registration: from then on accounts come from the company's sign-in system.

```mermaid
sequenceDiagram
    autonumber
    actor P as First admin
    participant App
    participant API
    participant KC as Keycloak
    participant DB as Database
    P->>App: opens acme.example.com/invite/{token}
    App->>API: POST /auth/invitations/lookup, then /auth/invitations/accept
    API-->>App: redirectUrl (Invitation, the realm's registration form, no account look-up)
    Note over P,KC: realm acme, Register
    P->>KC: registers, and verifies the email
    KC->>API: GET acme.example.com/auth/callback (see The Sign-in Callback)
    API->>API: the sign-in went through this organization's realm, the email is the invited one
    API->>DB: claim the pending User, Invitation Accepted, Membership Active (no inviter re-check for a first admin)
    API->>KC: close registration, give the realm console rights to connect identity providers
    API-->>App: OrgAuthToken cookie (this host only), result=signed_in
    Note over P: Invitation page, You joined Acme
    Note over P,KC: then the realm console: connect the company's sign-in, and name it on Organization, Sign-in
```

Closing registration runs after the acceptance (`EnterpriseInvitationAcceptedHandler`); if Keycloak fails, the acceptance stands and the sweeper closes it within 5 minutes, and the daily realm check keeps it closed.

**Written**

| Row | Change |
|---|---|
| `Invitation` | Accepted; a new first-admin invitation is refused from now on |
| `User`, `Membership` | the realm's account linked, Active, TenantAdmin |
| Keycloak | registration closed; the console rights `view-realm`, `view-identity-providers`, `manage-identity-providers` |

**Errors**

| Code | The person sees | Why |
|---|---|---|
| `INVITATION_WRONG_ORGANIZATION` (403) | for a different organization | the link opened on the shared address (the page moves to the host on its own) |
| `WRONG_REALM` (400) | open the link again | the sign-in did not go through the organization's realm |
| `INVITATION_ALREADY_USED` (410), `409` | used | the first admin joined already |

**Proved by:** `FirstAdminSignInTests.Accept_OnTheOrganizationsHost_OpensTheRealmsRegistration`, `FirstAdminSignInTests.Accept_OnTheSharedHost_Forbidden`, `FirstAdminSignInTests.Callback_OnTheHost_MakesTheFirstAdminAMemberOfTheRealm_AndClosesRegistration`, `FirstAdminSignInTests.Callback_ThroughTheSharedRealm_Refused`, `FirstAdminSignInTests.Callback_KeycloakFailsToCloseRegistration_TheAcceptanceStands_AndTheSweepClosesItLater`, `FirstAdminSignInTests.AfterAcceptance_TheLinkIsUsed_AndNoNewFirstAdminInvitation`, `FirstAdminSignInTests.TenantAdmins_AreTheRealmsUsersWithTheBuiltInAdminRoleAndAnActiveMembership`, `InvitationFlowHandlerTests.Callback_FirstAdminInvitation_SkipsTheCreatorReCheck`, `KeycloakProvisionerTests.IdentityProviderAdmin_CanManageIdentityProviders_AndNothingElse`; e2e `enterprise.spec.ts` "16.6 The first admin accepts on the organization's host; the realm closes registration (part 2)"; e2e `enterprise.spec.ts` "16B.2 The first admin accepts on the host and registers; registration closes"; e2e `enterprise.spec.ts` "16B.3 The first admin connects the company sign-in, sets a default role and opens a project"; TESTING.md 16.2, 16.3 and 16.4.

### Signing In on the Organization's Address

Everyone after the first admin signs in on the organization's host through its realm, usually straight to the company's sign-in. Who gets in depends on their membership and the organization's join policy.

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant App
    participant API
    participant KC as Keycloak
    participant Co as Company sign-in
    participant DB as Database
    P->>App: opens acme.example.com, Sign in
    App->>API: POST /auth/login (the host names Acme)
    API-->>App: redirectUrl (the realm, kc_idp_hint the company's alias)
    P->>Co: signs in with the work account
    Co->>KC: the person (first time: Keycloak makes the realm account)
    KC->>API: GET acme.example.com/auth/callback (see The Sign-in Callback)
    API->>DB: the realm's User and its Membership in Acme (no User created yet)
    alt Active
        Note over API: in
    else Inactive (removed by an admin)
        API-->>App: ACCESS_REMOVED (403)
    else Pending, with a pending invitation, the email verified
        API->>DB: Invitation Accepted with its role, Membership Active
    else Open join policy
        API->>DB: User of the realm, Membership Active, the default role
    else Invited people only
        API-->>App: INVITATION_REQUIRED (403), nothing written
    end
    API-->>App: OrgAuthToken cookie (this host only), result=signed_in
```

**Sign in with a password account** (`POST /auth/login?passwordSignIn=true`) skips the hint and shows the realm's own sign-in page, for the first admin's password account. An unknown alias shows that page too.

**Cookies.** The enterprise host uses its own host-only cookies (`OrgAuthToken`, `OrgIdToken`, with the `__Host-` prefix when secure), so the shared cookie the browser also sends is never read there, and the enterprise session never reaches another address.

**Written**

| Row | Change |
|---|---|
| `User` | a user of the realm, only when the person may join |
| `Membership`, `UserRole` | Open: Active with the default role. A pending invitation: Active with its role |
| `Invitation` | a pending one, Accepted |

**Errors**

| Code | The person sees | Why |
|---|---|---|
| `INVITATION_REQUIRED` (403) | refused, with Sign out | Invited people only, and no invitation |
| `ACCESS_REMOVED` (403) | refused | an admin removed the person; never re-added by the policy |
| `WRONG_REALM` (400) | sign in again | the sign-in went through another realm |
| `REAUTH_REQUIRED` (401) | sign in again | the session is past the organization's absolute lifetime |
| `404` | not found | the System sign-in, sign-up, organization creation and join links do not exist on this host |

**Proved by:** `EnterpriseHostSignInTests.Callback_ActiveMemberOnEnterpriseHost_SignsInWithHostOnlyCookiesOfItsOwn`, `EnterpriseHostSignInTests.Callback_UnknownPersonOnEnterpriseHost_IsRefusedAndNoUserIsCreated`, `EnterpriseHostSignInTests.Callback_Open_SomeoneNew_JoinsAsAUserOfTheRealm`, `EnterpriseHostSignInTests.Callback_Open_TwoFirstSignInsAtOnce_MakeOneUserAndOneMembership`, `EnterpriseHostSignInTests.Callback_RemovedMember_IsRefused_AndNotAddedAgain`, `EnterpriseHostSignInTests.Callback_SharedRealmUserWithTheSameSub_IsNotUsedOnTheEnterpriseHost`, `EnterpriseHostSignInTests.Callback_FlowThroughAnotherRealm_IsRefused`, `EnterpriseHostSignInTests.SignInSettings_TenantAdmin_ReadsAndChangesThem_AndSignInGoesToTheCompanysProvider`, `EnterpriseHostSignInTests.Me_BothCookies_EachHostReadsItsOwn`, `EnterpriseHostSignInTests.StartFlow_NotOfferedOnEnterpriseHost_Returns404`, `EnterpriseSignInTests.Join_PendingInvitation_IsAcceptedWithItsRole_WhateverThePolicy`, `EnterpriseSignInTests.Join_PreRegisteredOnly_AKnownUserWithoutAMembership_IsRefused`, `HostTokenReconciliationIntegrationTests.EnterpriseMismatch_Returns401ReauthRequired`; e2e `enterprise.spec.ts` "16.7 Invited people only: someone not invited is refused and offered Sign out (part 2)"; e2e `enterprise.spec.ts` "16B.4 An employee signs in through the company, joins with the default role, and works"; e2e `enterprise.spec.ts` "16B.6 The password sign-in stays reachable"; TESTING.md 16.5, 16.6 and 16.7.

### Inviting Someone into an Enterprise Organization

For someone the join policy would not let in (Invited people only), a guest, or a role other than the default.

```mermaid
sequenceDiagram
    autonumber
    actor A as Admin
    actor P as Invitee
    participant App
    participant API
    participant KC as Keycloak
    participant DB as Database
    A->>App: Invitations, Invite (on acme.example.com)
    App->>API: POST /api/invitations
    API->>DB: a pending User of the realm (never the shared-realm user with that email), Membership Pending, the role, Invitation
    API-->>App: the link, on the organization's host
    alt opens the link
        P->>App: opens it (on another address, the lookup's organizationOrigin moves the page to the host)
        App->>API: POST /auth/invitations/accept on the host
        API-->>App: redirectUrl (the realm's sign-in, the company's sign-in hint)
        Note over P,KC: then as Accepting an Invitation
    else just signs in on the host
        P->>KC: signs in through the company
        KC->>API: GET /auth/callback
        API->>DB: the verified email claims the pending User, Invitation Accepted with its role
    end
```

**Written:** as for [Accepting an Invitation](#accepting-an-invitation), with users of the organization's realm.

**Errors**

| Code | Why |
|---|---|
| `INVITATION_URL_NOT_CONFIGURED` (422) | no `auth.application.public-url`, so no host for the link |
| `INVITATION_WRONG_ORGANIZATION` (403) | accept called on another address |
| and those of [Accepting an Invitation](#accepting-an-invitation) | |

**Proved by:** `EnterpriseInvitationsTests.Invite_MakesAPendingUserOfTheRealm_WithTheLinkOnTheHost_NotTheSharedUserWithThatEmail`, `EnterpriseInvitationsTests.Lookup_GivesTheOrganizationsAddress_AndAcceptWorksOnItsHostOnly`, `EnterpriseInvitationsTests.SignIn_WithTheInvitedVerifiedEmail_AcceptsTheInvitationWithItsRole`, `EnterpriseInvitationsTests.SignIn_Open_AfterTheInvitationExpired_JoinsWithoutTheInvitationsRole`, `EnterpriseInvitationsTests.Bulk_InvitesEachEmail_WithAResultEach`, `FirstAdminSignInTests.SignIn_OnTheHostWithTheInvitedVerifiedEmail_AcceptsThePendingInvitationWithoutTheLink`, `InvitationsApiTests.Create_EnterpriseTenantWithoutPublicUrl_Unprocessable`; e2e `enterprise.spec.ts` "16.8 The first admin invites people; a link opened on the shared address moves to the host (part 2)"; TESTING.md 16.6.

### One Person, Two Accounts

The first admin has a password account in the realm. When they later sign in through the company with the same email, Keycloak offers to link the two, so they stay one GroundUp user.

```mermaid
sequenceDiagram
    autonumber
    actor P as First admin
    participant KC as Keycloak
    participant Co as Company sign-in
    participant API
    P->>Co: Sign in, through the company
    Co->>KC: the person, with the first admin's email
    KC-->>P: Account already exists, Add to existing account
    Note over P,KC: Keycloak confirms by email, or Try Another Way, Username and password
    P->>KC: the password account's password
    KC->>KC: the company identity linked to the existing realm account (the same sub)
    KC->>API: GET /auth/callback
    API->>API: the same User, an Active member
```

GroundUp writes nothing: the link is Keycloak's (its default first broker login flow, which GroundUp keeps). Accounts in two different realms (a contractor at two customers) stay two GroundUp users with the same email; nothing links them.

**Written:** nothing in GroundUp. Keycloak links the identity provider to the account.

**Errors:** none of GroundUp's. Without SMTP the realm cannot send the confirmation email (`auth.enterprise.smtp-password`), and the password is the way through.

**Proved by:** `KeycloakProvisionerTests.CreateRealmAsync_KeepsKeycloaksFirstBrokerLogin_WhichLinksAnExistingAccountAfterConfirmation`; e2e `enterprise.spec.ts` "16B.5 The first admin signs in through the company: one account, the same user"; TESTING.md 16.8.

### Someone Leaves the Company

The company disables the person in its own sign-in system. GroundUp is not told.

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant App
    participant API
    participant KC as Keycloak
    participant Co as Company sign-in
    Note over Co: the company disables the account
    P->>App: Sign in on acme.example.com
    App->>API: POST /auth/login
    API-->>App: redirectUrl (the realm, the company's sign-in hint)
    App->>KC: the browser goes to the realm
    KC->>Co: straight to the company's sign-in page
    Co-->>P: Account is disabled. The sign-in never comes back
    Note over P,API: a session already open lasts until auth.session.absolute-lifetime-minutes
    Note over App,API: to end it at once, an admin removes the member (see Leaving, and Being Removed)
```

**Written:** nothing. Removing the member makes the membership Inactive and rejects their tokens at once; their next sign-in gets `ACCESS_REMOVED`. Automatic removal from the company's directory is SCIM (GU-141).

**Errors:** none of GroundUp's.

**Proved by:** `EnterpriseHostSignInTests.Callback_RemovedMember_IsRefused_AndNotAddedAgain`; e2e `enterprise.spec.ts` "16B.7 A leaver the company disabled cannot sign in again"; TESTING.md 16.7 and 16.9.

## During a Session

Flows that change a session someone already has. Rules: [ARCHITECTURE.md, Sessions](../ARCHITECTURE.md#sessions-administrator-notes) and [Scoped Access](../ARCHITECTURE.md#scoped-access-gu-105).

### Switching Organizations

A person in several standard organizations moves between them without signing in again. An enterprise organization is a different account, on its own address: the person opens that address and signs in there, and both sessions live side by side in their own cookies.

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant App
    participant API
    participant DB as Database
    App->>API: GET /auth/me/tenants
    API-->>App: the organizations, current, switchable (an enterprise one false, with its address)
    Note over P: profile menu, Switch organization (or the picker after a sign-in)
    App->>API: POST /auth/set-tenant with tenantId
    API->>DB: an Active membership there, or the right to enter (an Admin above, a System Admin)
    API->>API: auth_time kept, within that organization's absolute lifetime
    API-->>App: a new AuthToken for the organization (roles of that organization)
    Note over P: the organization's For you page
```

Switching keeps `auth_time`, so it never restarts the session. On an organization's own address a session for another organization answers `409 TENANT_SWITCH_REQUIRED` until the person switches ([Signing In on an Organization's Own Address](#signing-in-on-an-organizations-own-address)).

**Written:** nothing. The new token carries the organization (`tid`) and its roles.

**Errors**

| Code | Why |
|---|---|
| `403` | no membership there and no right to enter |
| `REAUTH_REQUIRED` (401) | the session is past that organization's absolute lifetime (it can be shorter than the current one's) |
| `401` | not signed in |

**Proved by:** `MyTenantsTests.GetMyTenants_MultipleTenants_OnlyCurrentTenantHasCurrentFlag`, `MyTenantsTests.GetMyTenants_EnterpriseTenant_MarkedSwitchableFalse`, `TenantlessSessionTests.SetTenant_FromTenantlessSession_IssuesTenantScopedTokenAndPreservesAuthTime`, `TenantlessSessionTests.SetTenant_FromTenantlessSession_NotAMember_Returns403AndWritesNoCookie`, `AuthControllerTests.SetTenant_GroundUpTokenWithTid_PreservesAuthTime`, `SessionPolicyIntegrationTests.SetTenant_TenantAbsoluteCapStricterThanSessionAge_Returns401ReauthRequired`, `HostTokenReconciliationIntegrationTests.StandardMismatch_UserCanSwitchViaSetTenant_WithoutReAuth`, `EnterpriseHostSignInTests.Me_BothCookies_EachHostReadsItsOwn`; TESTING.md 3.3.

### Each Tab in Its Own Scope

One sign-in, several tabs, each in its own scope (an organization, or a project inside one). The tab names its scope on every request; the token only holds the default for new tabs.

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant App
    participant API
    participant DB as Database
    Note over P: tab 1 on /acme/projects/ALPHA, tab 2 on /acme/projects/BETA
    App->>API: GET /api/... with X-GroundUp-Scope project:{Alpha's id} (tab 1)
    API->>DB: may this person enter Alpha? (cached two minutes, cleared by a permission change)
    API-->>App: the answer, in Alpha
    App->>API: GET /api/... with X-GroundUp-Scope project:{Beta's id} (tab 2)
    API-->>App: the answer, in Beta
    Note over P: Make this my default
    App->>API: POST /auth/set-scope (levelKey, scopeId)
    API-->>App: a new AuthToken whose scp is the project: the default for new tabs, open tabs unchanged
```

Without the header the token's defaults apply: `scp`, else `tid`, else System. The header is ignored on `/auth/*` (except `GET /auth/me`) and `/setup/*`.

**Written:** nothing.

**Errors**

| Code | Why |
|---|---|
| `400 INVALID_SCOPE` | a malformed header |
| `404 SCOPE_NOT_FOUND` | a scope that does not exist, or one the person may not enter (the same answer) |
| `401 REAUTH_REQUIRED` | a scope in an enterprise organization, or past that organization's lifetime |
| `401` | the session was revoked in that organization |
| `403` | on an organization's own address, a scope of another organization |

**Proved by:** `RequestScopeApiTests.Members_TwoTeamsOneToken_EachRequestListsItsTeam`, `RequestScopeApiTests.Me_TwoOrganizationsOneToken_EachRequestDescribesItsScope`, `RequestScopeApiTests.Header_ScopeNotAllowedOrUnknown_SameNotFound`, `RequestScopeApiTests.Header_Malformed_BadRequest`, `RequestScopeApiTests.Header_AccessRemoved_NextRequestNotFound`, `RequestScopeApiTests.Header_EnterpriseOrganization_ReauthRequired`, `RequestScopeApiTests.Header_ScopeOfAnotherOrganizationThanTheHost_Forbidden`, `RequestScopeApiTests.Header_OnAuthAndSetupPaths_Ignored`, `ScopeSessionTests.SetScope_IntoATeamTheyAreAMemberOf_IssuesTidAndScp_AndMeShowsTheTeamAndItsChain`, `ScopeSessionTests.SetScope_TeamOfTheirTenantButNotTheirs_Returns403`; e2e `scope-per-tab.spec.ts` "8.2 Two tabs, two projects: an action in one leaves the other"; e2e `scope-per-tab.spec.ts` "8.3 Make this my default: new tabs open there; open tabs stay"; e2e `scope-per-tab.spec.ts` "8.5 Sam, System Admin, in two organizations in two tabs"; TESTING.md Part 8.

### Leaving, and Being Removed

A member leaves an organization, or an admin removes them. Either way, every token the person holds for that organization stops working at once.

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    actor A as Admin
    participant App
    participant API
    participant DB as Database
    alt the person leaves
        Note over P: Session page, Leave
        App->>API: POST /auth/tenants/{tenantId}/leave
        API->>API: not the last Tenant Admin
    else an admin removes them
        Note over A: Members, Remove
        App->>API: DELETE /api/members/{userId} (auth.members.delete, the right to remove each role)
    end
    API->>DB: Membership Inactive, their roles there removed (a removal also ends their memberships below it)
    API->>API: reject their tokens for that organization issued before now, evict their cached permissions
    API-->>App: 200 (a leaver whose current organization it was: currentTenantId null, a session with no organization)
    Note over P: their next request with an old token for it: 401. A refresh: refused
```

The cut-off is immediate on the instance that handled it. Other instances accept such a token until it expires, at most the token lifetime (default 15 minutes), until the caching module shares revocations (GU-47). Tokens for the person's other organizations keep working. Rejoining (an invitation, a join link, the default tenant) reuses the same membership row.

**Written**

| Row | Change |
|---|---|
| `Membership` | Inactive |
| `UserRole` | the person's roles in that organization removed |
| `Invitation` | a pending one for a removed pending member, revoked |
| in memory | the revocation cut-off for (user, organization); the cached permissions evicted |

**Errors**

| Code | Why |
|---|---|
| `403` | the last Tenant Admin cannot leave (`LAST_ADMIN` when removing their role) |
| `404` | not a member |
| `403` (removing) | the admin lacks `auth.members.delete`, or the right to remove one of the roles |

**Proved by:** `LeaveTenantTests.LeaveTenant_NonCurrentTenant_DeactivatesMembership_Returns200`, `LeaveTenantTests.LeaveTenant_CurrentTenant_BecomesTenantlessAndIsNotMovedToAnotherTenant`, `LeaveTenantTests.LeaveTenant_SoleTenantAdmin_Returns403Forbidden`, `LeaveTenantTests.LeaveTenant_RemovesTheLeavingUsersRolesInThatTenantOnly`, `LeaveTenantTests.LeaveTenant_NotAMember_Returns404`, `MembersApiTests.Remove_AsTenantAdmin_DeactivatesTheMemberAndRevokesTheirToken`, `MembersApiTests.Remove_PendingMember_DeactivatesIt`, `InvitationsApiTests.RemovingThePendingMember_RevokesTheirInvitation`, `TokenRevocationIntegrationTests.CookieTokenHeldBeforeLeave_IsRejectedAfterwards`, `TokenRevocationIntegrationTests.BearerTokenHeldBeforeLeave_IsRejectedAfterwards`, `TokenRevocationIntegrationTests.LeavingOneTenant_TokenForTheOtherTenantKeepsWorking`, `TokenRevocationIntegrationTests.RevokedToken_CannotBeRefreshed`, `TokenRevocationIntegrationTests.LeaveRejoinAndSignInAgain_NewTokenWorks`, `TokenRevocationIntegrationTests.Leave_EvictsCachedPermissionsForThatTenant`; TESTING.md 3.4, 3.6 and 10.9.

### Token Refresh

The session token lives `auth.session.token-lifetime-minutes` (default 15), which is also the inactivity timeout. While the person is active, the API reissues it in the app, without Keycloak.

```mermaid
sequenceDiagram
    autonumber
    participant App
    participant API
    participant DB as Database
    App->>API: any request, the token past half its lifetime
    API->>API: TokenRefreshMiddleware: the session has an organization, and is within the absolute lifetime
    API->>DB: the membership is still Active (or the person may still enter)
    alt still a member
        API->>DB: the roles now, the scope still under the organization
        API-->>App: the response, with a new AuthToken (same auth_time, scp kept)
    else not any more
        API-->>App: the response, the cookie cleared, so the next request is refused
    end
    Note over App,API: POST /auth/refresh does the same on demand, and answers 401 REAUTH_REQUIRED past the limit
```

A refresh never extends the session past `auth_time` plus the absolute lifetime: the new token's expiry stops there, and once it is reached nothing refreshes ([Signing In Again After the Session Limit](#signing-in-again-after-the-session-limit)). A session with no organization is not refreshed. On an enterprise host the refreshed token goes in that host's own cookie.

**Written:** nothing.

**Errors**

| Code | Why |
|---|---|
| `REAUTH_REQUIRED` (401, `POST /auth/refresh`) | past the absolute lifetime |
| `403` (`POST /auth/refresh`), the cookie cleared | the membership is gone |

**Proved by:** `TokenRefreshIntegrationTests.AuthenticatedRequest_TokenPast50Percent_RefreshesWithNewCookie`, `TokenRefreshIntegrationTests.AuthenticatedRequest_PastAbsoluteSessionCap_DoesNotRefreshToken`, `SessionPolicyIntegrationTests.Refresh_SessionPastAbsoluteLifetime_Returns401ReauthRequired`, `SessionPolicyIntegrationTests.SetTenant_SessionNearCap_TokenExpiryStopsAtCap`, `ScopeSessionTests.Refresh_InATeam_KeepsScp`, `ScopeSessionTests.Refresh_TeamDeleted_DropsScp`, `TokenRevocationIntegrationTests.RevokedToken_CannotBeRefreshed`, `EnterpriseHostSignInTests.Refresh_OnEnterpriseHost_WritesTheEnterpriseCookie`; TESTING.md 3.10.

### Signing Out

Signing out ends the app's session and Keycloak's, so the next sign-in asks for credentials again.

```mermaid
sequenceDiagram
    autonumber
    actor P as Person
    participant App
    participant API
    participant KC as Keycloak
    Note over P: profile menu, Sign out
    App->>API: POST /auth/logout
    API->>API: clear AuthToken, IdToken and the antiforgery cookie (on an enterprise host, its own cookies)
    API-->>App: logoutUrl (the host's realm, id_token_hint, back to this host's /)
    App->>KC: the browser goes to logoutUrl
    KC->>KC: ends its session (and, through the company's provider, theirs when it supports it)
    KC-->>P: back to the app's / (with no id_token_hint: Keycloak asks Do you want to log out?)
```

**Sign out of this app** on the Session page calls the same endpoint but does not go to `logoutUrl`, so Keycloak's session stays and the next sign-in is silent (used to test single sign-on). Revocation is not needed: the cookie is gone, and the token it held expires within the token lifetime.

**Written:** nothing.

**Errors:** none.

**Proved by:** `AuthControllerTests.Logout_ClearsCookieAndReturns200WithLogoutUrl`, `AuthControllerTests.Logout_ExpiresTheAntiforgeryCookie`, `AuthControllerTests.Logout_LogoutUrlContainsRealmFromKeycloakOptions`, `TenantlessSessionTests.Logout_TenantlessSession_ReturnsLogoutUrlAndClearsCookie`, `EnterpriseHostSignInTests.Logout_OnEnterpriseHost_EndsTheRealmsSessionAndClearsOnlyItsCookies`; TESTING.md 3.2 and 3.10.
