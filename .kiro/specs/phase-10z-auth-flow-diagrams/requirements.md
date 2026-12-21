# Requirements: Auth flow reference diagrams (GU-84)

The last story of Phase 10. GroundUp's sign-in and onboarding flows are built and tested, but they are explained only in pieces: ARCHITECTURE.md sections per story, the two manual guides, and `.kiro/specs/phase-10-cleanup/auth-flows-design.md` (1,532 lines, written before most of the flows were built, out of date since GU-69). A reader cannot see one flow from end to end, or tell which test proves it.

**Today:**
- Nine `FlowType` values. Six have a handler or a caller (`NewOrganization`, `Invitation`, `JoinLink`, `Login`, `SimpleSignup`, `SystemLogin`). `EnterpriseFirstAdmin` and `EnterpriseSsoAutoJoin` are never used: the first admin uses the Invitation flow, and company sign-in is Login on the organization's host. `TokenRefresh` is used only as sample data in one repository test; token refresh never creates a flow state.
- `FlowType` is stored as an integer with explicit values (`AuthFlowStateConfiguration`: `HasConversion<int>()`), so removing values changes no other value and needs no migration.

## Decisions (backlog review with Rob, 2026-12-20)

| # | Decision |
|---|---|
| D1 | **Where:** `docs/auth-flows.md`, next to `docs/enterprise-admin-guide.md`, linked from ARCHITECTURE.md. `.kiro/specs/phase-10-cleanup/auth-flows-design.md` is deleted (git keeps it). |
| D2 | **How much:** one Mermaid sequence diagram per flow, each with a short table of what is written to the database and the error outcomes, and one decision diagram for the sign-in callback. |
| D3 | **Kept honest:** each flow names the integration or e2e tests that prove it. |
| D4 | **Two PRs:** standard organizations first, then enterprise organizations and the flows that apply to both. |
| D5 | **Not drawn:** social login (Keycloak treats it as any identity provider); native and Bearer clients and API keys (GU-79, GU-80, Phase 26, add their diagrams when built). |
| D6 | **Cleanup:** remove the unused `FlowType` values `EnterpriseFirstAdmin`, `EnterpriseSsoAutoJoin` and `TokenRefresh` (Rob, 2026-12-21: token refresh stays as built, in the app only; only the enum value goes). |
| D7 | **A test checks the references** (Rob, 2026-12-21): every test and TESTING.md part that the document names exists, so a rename fails the build until the document follows. |

## Requirements

### Requirement 1: The document

1. `docs/auth-flows.md` opens with who it is for (a developer building on GroundUp, or reviewing its security), a legend of the participants, and a contents list.
2. **Participants**, the same names in every diagram: Person (the browser), App (the client, Project Tracker's web app as the example), API (GroundUp in the consuming app), Keycloak (the shared realm, or the organization's realm), Company sign-in (the enterprise's own identity provider), Database.
3. **Each flow** has:
   1. one or two sentences: who starts it and when;
   2. a Mermaid sequence diagram: the pages the person sees (Project Tracker's, as the example), the endpoints called, the redirects, and the decisions;
   3. a table **Written**: the rows created or changed (user, membership, role, tenant, invitation, flow state, and so on);
   4. a table **Errors**: each error code the flow can end with, what the person sees, and why;
   5. **Proved by**: the test classes and methods (integration, and e2e where one exists), and the TESTING.md part that walks it by hand.
4. GitHub renders the diagrams (plain Mermaid, no plugins). Each diagram fits on a screen; a flow too big for one is split.
5. The document describes the code as it is. Where the code and an older document disagree, the code wins and the older document is corrected or left to the spec history.

### Requirement 2: The sign-in callback

1. One decision diagram for `GET /auth/callback`: the state lookup, the state cookie check, a used, expired or failed state, an identity-provider error, the code exchange and nonce check, the hand-off to the flow's handler by `FlowType`, and the outcome (the redirect to the return URL with `result=` or `error=`, or JSON without one).
2. The flow diagrams refer to it instead of repeating it.

### Requirement 3: Standard organizations (PR 1)

The shared realm, on the app's address or an organization's own host.

1. First run: the setup wizard and the first System Admin.
2. Simple sign-up into the default tenant.
3. Sign-up that creates an organization, with email verification on (the 30-minute window and the other-browser case, GU-75).
4. Creating another organization from a session, and from a session with no organization.
5. Sign-in: one membership, several (the picker), none (a session with no organization).
6. Sign-in on an organization's own host (the host names the organization; no picker).
7. A System Admin's sign-in, including on an organization's host.
8. Accepting an invitation: a new person, someone already signed up, the wrong account, and someone already a member.
9. Joining through a join link: a new person, an existing member, a revoked, expired or used-up link.
10. Signing in again when the session reached its limit (`REAUTH_REQUIRED`, forced sign-in).

### Requirement 4: Enterprise organizations and the flows for both (PR 2)

1. Creating an enterprise organization: by a System Admin, and self-service by a verified person; the realm provisioning.
2. The first admin: the invitation, registering in the organization's realm, the realm closing registration.
3. Signing in on the enterprise host: through the company's sign-in system or with a password; the join policy (Open, Invited people only); the refusals (`INVITATION_REQUIRED`, `ACCESS_REMOVED`, a session for another organization).
4. Inviting someone into an enterprise organization.
5. One person, two accounts in the realm, linked into one.
6. Switching organizations, including between a standard and an enterprise organization.
7. Each tab in its own scope (`set-scope`).
8. Leaving an organization, and an admin removing a member or a role (the token cut-off, GU-71).
9. Token refresh (sliding, up to the absolute lifetime).
10. Signing out, on the app's address and on an organization's host.
11. Someone leaving the company: disabled in the company's sign-in system, they cannot sign in again (e2e 16B.7); their GroundUp session lasts until its absolute lifetime, because GroundUp is not told (D6 of GU-69).

### Requirement 5: Links and cleanup

1. ARCHITECTURE.md links `docs/auth-flows.md` from its sign-in sections; `docs/enterprise-admin-guide.md` links the enterprise flows.
2. `.kiro/specs/phase-10-cleanup/auth-flows-design.md` is deleted. Finished specs that mention it stay as they are.
3. `FlowType.EnterpriseFirstAdmin`, `FlowType.EnterpriseSsoAutoJoin` and `FlowType.TokenRefresh` are removed; the other values keep their numbers. The repository test that used `TokenRefresh` as sample data uses `Login`.

### Requirement 6: The references are checked

1. A unit test reads `docs/auth-flows.md` and fails, listing each broken reference, when a named .NET test class or method, an e2e test title, or a TESTING.md part does not exist.
2. It also fails when a flow names no test, unless the flow says why on a `No test:` line.
