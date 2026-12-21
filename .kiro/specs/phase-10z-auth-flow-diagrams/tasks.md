# Tasks: Auth flow reference diagrams (GU-84)

Requirements and design approved (2026-12-21). One numbered task at a time, then stop for Rob's review.

**Gap analysis (applied to the design and below):**
- Mermaid reads `;` and `#` in a message as a line break and an entity, and a flowchart label with `{`, `(` or `|` breaks unless quoted: added to the conventions (design §2).
- ARCHITECTURE.md and the admin guide will link headings of the document; a renamed heading would break them silently. The reference check also checks those anchors (design §5).
- A test class name can exist in both GroundUp's and Project Tracker's test projects; the check accepts either (design §5).
- Nothing checks that GitHub renders the diagrams. Each PR's task ends with opening the document on the pushed branch on GitHub and confirming every diagram draws.
- Task 1's document has only the callback, so the callback names its proof too (`CallbackReturnUrlTests`, the unit `AuthFlowServiceTests`); the check then has references from the first task.
- `FlowType` is not used by name anywhere outside .NET (no JSON or web use of the removed names; checked with `git grep`).

## PR 1: The frame, the callback, standard organizations

- [x] 1. The frame, the callback and the check
  - [x] 1.1 `docs/auth-flows.md`: the introduction, how to read a diagram, the contents (all 21 flows, the PR 2 ones marked "to come"), the sign-in callback (decision diagram, the handlers table, the security properties, Proved by), checked against `AuthFlowService` and the handlers
  - [x] 1.2 `AuthFlowsDocTests` (design §5): every flow names its proof, the .NET, e2e and TESTING.md references exist, the ARCHITECTURE.md and admin guide anchors exist
  - [x] 1.3 `FlowType`: remove `EnterpriseFirstAdmin`, `EnterpriseSsoAutoJoin`, `TokenRefresh`; the summary says the numbers are stored and never reused; `AuthFlowStateCleanupSweeperTests` uses `Login`
  - [x] 1.4 Delete `.kiro/specs/phase-10-cleanup/auth-flows-design.md`
  - [x] 1.5 Build; GroundUp unit and integration suites green
  - **Stop: Rob reviews.**
- [x] 2. Standard organizations: joining
  - [x] 2.1 The setup wizard; simple sign-up; sign-up that creates an organization (email verification, the 30-minute window, the other browser); creating another organization
  - [x] 2.2 Accepting an invitation; joining through a join link
  - [x] 2.3 Each flow checked against its code and its tests; a step no test proves is listed for the PR (a small test added, or a story)
  - [x] 2.4 Unit suite green (the reference check)
  - Gap found (for the PR): `POST /setup/complete` succeeding over HTTP has no test of its own; `BootstrapConcurrencyTests` covers the service and every e2e run starts from `dev-setup.ps1`, which calls it. No story: the coverage is enough.
  - **Stop: Rob reviews.**
- [x] 3. Standard organizations: signing in
  - [x] 3.1 Signing in (one, several, no organization); on an organization's own address; a System Admin's sign-in; signing in again after the session limit
  - [x] 3.2 Each flow checked against its code and its tests (as 2.3)
  - [x] 3.3 ARCHITECTURE.md: the links in "Sessions (Administrator Notes)", "Email Verification" and "Members, Invitations and Join Links"
  - [x] 3.4 All suites green; push; the diagrams draw on GitHub
  - The diagrams were also rendered with Mermaid 11 in Chromium (all 13 draw, no errors); no new gaps in task 3.
  - **Stop: Rob reviews PR 1. Open the PR.**

## PR 2: Enterprise organizations, during a session

- [x] 4. Enterprise organizations
  - [x] 4.1 Creating an enterprise organization; the first admin; signing in on the organization's address; inviting someone; one person, two accounts; someone leaves the company
  - [x] 4.2 Each flow checked against its code and its tests (as 2.3)
  - [x] 4.3 ARCHITECTURE.md "Enterprise Organizations" and `docs/enterprise-admin-guide.md` link the flows
  - [x] 4.4 Unit suite green
  - No gaps: linking two accounts and a leaver are Keycloak's and the company's; e2e 16B.5 and 16B.7 walk them, and `KeycloakProvisionerTests` proves the realm keeps the first broker login that links.
  - **Stop: Rob reviews.**
- [ ] 5. During a session
  - [ ] 5.1 Switching organizations; each tab in its own scope; leaving and being removed; token refresh; signing out
  - [ ] 5.2 Each flow checked against its code and its tests (as 2.3); the contents no longer say "to come"
  - [ ] 5.3 BUILD_PHASES.md: GU-84 done; the gaps found, with their stories
  - [ ] 5.4 All suites green; push; the diagrams draw on GitHub
  - **Stop: Rob reviews PR 2. Open the PR.** After the merge: GU-84 and GU-9 to Done.
