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
- **Written:** the rows created or changed, by entity (`User`, `Tenant`, `UserTenant` (a membership), `UserRole`, `Invitation`, `JoinLink`, `AuthFlowState`).
- **Errors:** the error codes the flow can end with, what the person sees, and why.
- **Proved by:** the tests that prove it, and the part of the web app's manual guide (`apps/ProjectTracker/ProjectTracker.Web/TESTING.md`) that walks it by hand. A unit test (`AuthFlowsDocTests`) fails when a named test or part no longer exists.

Every sign-in goes through Keycloak and back to `GET /auth/callback`; [The Sign-in Callback](#the-sign-in-callback) shows that part once, and the flows refer to it.

## Contents

- [The Sign-in Callback](#the-sign-in-callback)
- **Standard organizations** (the shared realm): first run, simple sign-up, sign-up that creates an organization, creating another organization, accepting an invitation, joining through a join link, signing in, signing in on an organization's own address, a System Admin's sign-in, signing in again after the session limit (to come)
- **Enterprise organizations** (their own realm): creating one, the first admin, signing in on the organization's address, inviting someone, one person with two accounts, someone leaves the company (to come)
- **During a session:** switching organizations, each tab in its own scope, leaving and being removed, token refresh, signing out (to come)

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

To come (GU-84, PR 1).

## Enterprise Organizations

To come (GU-84, PR 2).

## During a Session

To come (GU-84, PR 2).
