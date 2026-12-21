# Spec: Email verification and the sign-up window (GU-74, GU-75)

One document: the decisions, the requirements and the design. The change is small (one default, its tests, and the docs).

**Today:**
- Keycloak's realm setting **Verify email** decides whether someone with an unverified email can finish signing in. Project Tracker's dev realm has it off unless `.env` sets `KC_VERIFY_EMAIL=true`. Enterprise realms are created with it on.
- GroundUp itself reads `email_verified` in four places:
  1. `SignInUserResolver`: a sign-in claims a pending user record (made by an invitation) only with a verified email.
  2. `InvitationFlowHandler`: with `auth.invitations.require-verified-email` on, accepting an invitation needs a verified email (`EMAIL_NOT_VERIFIED`).
  3. `EnterpriseSignIn`: on an enterprise host, the invitation is found through the pending user that the verified email claimed (step 1), so under Pre-registered only an unverified email is refused (`INVITATION_REQUIRED`).
  4. `EnterpriseOrganizationService.HasVerifiedSharedRealmEmailAsync`: with `auth.enterprise.creation` = `verified-users`, only a verified shared-realm account creates an enterprise organization.
- Nothing records that these four are the whole rule, so a reader cannot tell whether an unverified sign-in elsewhere is a gap.
- **The sign-up window (GU-75).** `POST /auth/signup` saves the flow state (with the organization name typed at sign-up) and the `AuthState` cookie for `AuthOptions.FlowStateExpirationMinutes`, 10 by default. With Verify email on, Keycloak holds the registration until the person clicks the link in the email. Keycloak keeps that registration open for its **Login timeout** (`accessCodeLifespanLogin`, 30 minutes by default, not overridden by `realm.json` or by enterprise realms); the email's link expires sooner, but the person can ask Keycloak to resend it while the registration is open. So between 10 and 30 minutes Keycloak still finishes the sign-up, and the app answers `FLOW_EXPIRED`: the person is not signed in and the organization is not created.
- **A different browser.** If the person opens the email's link in another browser or device, Keycloak verifies the email but has no registration there to finish, so the app's callback is never reached. The person signs in later and has no organization; the name typed at sign-up is lost.

## Decisions (backlog review with Rob)

| # | Decision |
|---|---|
| D1 | **No app-wide refusal of unverified sign-ins.** The four checks above stay as they are and are the whole rule; everything else follows the realm's Verify email. Written down in ARCHITECTURE.md. Rejected: a GroundUp setting that refuses every unverified sign-in, since it repeats what Keycloak's Verify email already does, for every realm. |
| D2 | **The dev realm keeps Verify email off by default** (`docker-compose.keycloak.yml` defaults `KC_VERIFY_EMAIL` to `false`), so the tests and quick runs need no mailbox; `.env` turns it on. |
| D3 | **The sign-up window becomes 30 minutes,** Keycloak's default Login timeout: `FlowStateExpirationMinutes` defaults to 30, for every flow (the same state serves login, invitations and join links, and none is harmed by a longer window: the state is single-use, bound to the browser by the `AuthState` cookie, and swept once expired). |
| D4 | **The other-browser case is accepted and documented.** Rejected: keeping a pending sign-up record until verification, because the app does not know which Keycloak account is signing up until the callback, so it cannot attach the organization name to the person who later signs in. |

## Requirements

### Requirement 1: The sign-up window

1. `AuthOptions.FlowStateExpirationMinutes` defaults to 30. The flow state's `ExpiresAt` and the `AuthState` cookie's expiry both follow it, as today.
2. It stays configurable (`GroundUp:Auth:FlowStateExpirationMinutes`). The test host and Project Tracker's development settings use 30.
3. The web app's message for `FLOW_EXPIRED` says "over 30 minutes".

### Requirement 2: The verification rule is written down

1. ARCHITECTURE.md has a short section: what Keycloak's Verify email decides, the four places GroundUp reads `email_verified` and why each needs it, that nothing else refuses an unverified email (D1), the dev default (D2), and the sign-up window with the other-browser case (D3, D4).
2. The `AuthState` row in ARCHITECTURE.md's cookie table says 30 minutes.

### Requirement 3: The manual guides

1. TESTING.md's Troubleshooting has a row for "signed in, but the organization typed at sign-up was not created": the email's link was opened in another browser, or after 30 minutes. What to do: sign in and create the organization from the Session page.
2. The API guide (`.kiro/specs/phase-10c-auth-dispatcher/MANUAL_TESTING.md`) Part 13 says 30 minutes, and its "Known behavior to decide on" note records the decision.

### Requirement 4: Jira

1. GU-74 and GU-75 get a comment with the decisions (D1 to D4) and the PR.

## Design

- **Code:** one default in `AuthOptions` and its XML doc. `AuthFlowService` already passes the value to the flow state (`Lifetime`) and the cookie (`Expires`); nothing else changes. `AuthFlowStateService.DefaultLifetime` (15 minutes) applies only when a caller passes no lifetime, which `AuthFlowService` never does; it stays.
- **Settings files:** `tests/GroundUp.Tests.Host/appsettings.Development.json` and `apps/ProjectTracker/ProjectTracker.Api/appsettings.Development.json` change 10 to 30.
- **Web:** `outcomeMessages.ts` (`FLOW_EXPIRED`) says 30 minutes.

**Tests:**
- Unit (`AuthFlowServiceTests`): `AuthOptions` defaults to 30; `InitiateFlowAsync` passes a 30-minute lifetime to the flow state and sets the `AuthState` cookie to expire 30 minutes later (the existing tests set 10 explicitly; they use the default instead).
- Integration (`SimpleSignupFlowTests`): `POST /auth/signup` with an organization name saves a flow state whose `ExpiresAt` is 30 minutes after `CreatedAt`, and sets an `AuthState` cookie expiring about 30 minutes later.
- No e2e change: no e2e test waits for a flow to expire.

**Out of scope:** reading the realm's Login timeout from Keycloak to set the window (one more admin call per start, for a value that rarely changes); a pending sign-up record (D4).
