# Tasks: Enterprise organizations, part 3: the walkthrough (GU-69)

Requirements and design approved (2026-12-20, with D8: the creator manages the first admin's invitation until a first admin joins). One numbered task at a time, then stop for Rob's review.

**Gap analysis (applied below):**
- The first-admin endpoints check System Admins in `EnterpriseOrganizationService.RequireSystemAdminAsync`; D8 widens that one check. "No first admin has joined" means the organization has no Accepted `FirstAdmin` invitation.
- `created-by-me` is for any signed-in person and returns only their own organizations (`Tenant.CreatedBy`).
- `FirstAdminAcceptUrl` is returned even when the email could not be handed to the sender, since the link is the way to deliver it.
- `ProjectTracker.Tests.Integration` `EnterpriseOrganizationApiTests` expects `SYSTEM_ADMIN_REQUIRED` for a non-admin; with the seeder it gets `EMAIL_NOT_VERIFIED` or creation, so the test changes with task 2.
- The e2e helper `sendInvitations` keeps working (the result rows still say Invited); Part 16's 16.1 checks the creation dialog's text, updated in task 4.
- e2e Part 16B deletes the `corp-idp` employees it created, so `corp-idp` does not grow with every run.

## PR 1: Copy link and self-service, the API

- [x] 1. The link returned once
  - [x] 1.1 `SentInvitationDto(Invitation, AcceptUrl)`; `InvitationBatchItemDto.AcceptUrl`; `EnterpriseOrganizationDto.FirstAdminAcceptUrl` (design §2)
  - [x] 1.2 `InvitationService`: `SendAsync` returns the link; `CreateAsync`, `ResendAsync` and `CreateManyAsync` return it; `IInvitationService` and `InvitationsController` updated
  - [x] 1.3 `FirstAdminInvitations.SendAsync` returns the link; `EnterpriseOrganizationService` create, first-admin create and resend return it; the interface and controller updated
  - [x] 1.4 Unit and integration tests: the link from every write (on the host for an enterprise invitation), none from any read; existing tests that read the old response shape updated
  - [x] 1.5 The web app's API layer and the First admin panel follow the new response shapes, so main works between PR 1 and PR 2 (the pages use the links in task 3)
- [x] 2. Self-service
  - [x] 2.1 The creator's access to the first-admin endpoints and `realm-status` until a first admin joins (D8, design §4); refused to others and after acceptance
  - [x] 2.2 `GET /api/organizations/enterprise/created-by-me` (id, name, address, first admin's email and status)
  - [x] 2.3 `SystemSettingSeeding` shared by `DevSettingsSeeder` and the new `ProjectTrackerSettingsSeeder` (`auth.enterprise.creation` = `verified-users`); dev `auth.enterprise.max-per-creator` = 50
  - [x] 2.4 Unit tests (the creator's access, the seeder keeps a value); integration (GroundUp: the creator's access and `created-by-me`; Project Tracker: `EnterpriseOrganizationApiTests` for the seeded setting)
  - [x] 2.5 All suites green
  - **Stop: Rob reviews PR 1. Open the PR.**

## PR 2: Copy link and self-service, the pages

- [x] 3. Copy link on the pages
  - [x] 3.1 `CopyLinkField` from `ShowLinkDialog`; `ShowLinkDialog` takes a title and warning (join links keep their wording)
  - [x] 3.2 Members › Invite result table: **Copy link** per created row and the note (design §3.1); Invitations › Resend shows the new link (§3.2)
  - [x] 3.3 The creation dialog and the First admin panel show the link (§3.3, §3.4)
- [x] 4. The creator's organizations, tests
  - [x] 4.1 `CreateEnterprisePanel` lists the organizations from `created-by-me` with **First admin** (design §4)
  - [x] 4.2 Vitest (the copy field's fallback, the result table's links); e2e 16.1 to 16.9 updated for the dialogs, reading links from the page where they now show
  - [x] 4.3 All suites and e2e green
  - **Stop: Rob reviews PR 2. Open the PR.**

## PR 3: `corp-idp` and the company e2e

- [x] 5. `corp-idp` and the creator
  - [x] 5.1 `keycloak/corp-idp.json` and its mount in `docker-compose.keycloak.yml` (design §5); `keycloak.md`'s `corp-idp` section
  - [x] 5.2 `dev-setup.ps1` creates or updates Olive Owner, verified, on every run (design §6)
  - [x] 5.3 Checked on the dev stack: recreating the Keycloak container (`up -d keycloak`) imports `corp-idp`; `dev-setup.ps1` run twice leaves one verified Olive
- [x] 6. A company on `corp-idp` in e2e
  - [x] 6.1 `keycloakAdmin.ts`: `connectCorpIdp`, `ensureKeycloakUser` in `corp-idp`, `setKeycloakUserEnabled`, `deleteKeycloakUser`
  - [x] 6.2 Part 16B in `enterprise.spec.ts` (design §7, steps 1 to 7), cleaning up its realm, organization and `corp-idp` employees
  - [x] 6.3 R1 and R2 checked on the way: the linking screens of Keycloak 26.3, and whether the console needs another view role (if so, the role is added to part 2's rights with its test, and ARCHITECTURE.md says so)
    - **Found (Keycloak 26.3):** R1: linking goes Account already exists › **Add to existing account** › Keycloak first tries to confirm by email (with the dev SMTP copied without its password: "Failed to send email") › **Try Another Way** › **Username and password** ("Link your account by logging in.") › the realm account's password. The guide and TESTING.md say so, and that a realm with working email sends a confirmation email instead. R2: no change: with part 2's rights the Tenant Admin's console shows Identity providers, Add provider and a provider's settings (also Realm roles, Realm settings and User federation to view).
  - [x] 6.4 All suites and e2e green
  - **Stop: Rob reviews PR 3. Open the PR.**

## PR 4: the walkthrough and the guide

- [x] 7. TESTING.md Part 16
  - [x] 7.1 Part 16 rewritten (design §8): the S0 check, the names each run, 16.1 to 16.12, Starting mid-part, What it leaves behind; Keycloak 26.3 labels
  - [x] 7.2 Run once from a reset environment and once more on the same data; fix what does not work as written
    - **Kiro's run (2026-12-20):** every step in one browser context on the dev stack (not reset, to keep Rob's data; ten runs on the same data). Found and fixed: the first admin's invitation opened the sign-in page, not registration (the account look-up in the organization's realm got 403 from the shared realm's admin client; now registration with no look-up, test reproduces it); the Invite dialog's help text said links are never shown. Written to what Keycloak 26.3 shows: registration fills only Username; the realm cannot send email without `auth.enterprise.smtp-password`, so the tester marks Ada verified in the console; a refused person's Sign out asks "Do you want to log out?"; signing out on the host ends the Corp session, so one window works; a Member cannot create projects, so Ada opens an Open project and Ana creates an issue. **Claude's run (2026-12-20, Acme 12202306):** every step passed but 16.3 step 1. Fixed from its report: the gear had no Sign-in (an organization resolved from its address lost its `enterprise` tag; the tags now flow through the scope chain and `/api/scopes/resolve`, tested, and e2e 16B opens Sign-in from the gear); the default-role list offered project roles (now only roles people receive in the organization); the Session row "Signed in with password" is "Signed in at" (it is the identity provider's sign-in time, however the person signed in); steps that start on Session now open the organization first (the gear lists its pages only there). Claude's check of the four fixes on Acme 12202306: all pass; from it, the Session page no longer says "Not switchable here" for the organization the session is in.
- [ ] 8. The guide and wrap-up
  - [ ] 8.1 `docs/enterprise-admin-guide.md` (design §9)
  - [ ] 8.2 ARCHITECTURE.md (Copy link, self-service in Project Tracker, the guide's link); BUILD_PHASES.md part 3 built; a Jira comment on GU-69
  - [ ] 8.3 All suites and e2e green
  - **Stop: Rob reviews PR 4. Open the PR.**
- [ ] 9. After the merge: switch to main and pull; tick this list; delete the merged branch; GU-69 and its epic's open items to Done (GU-9 stays as its own phase decides).
