# Tasks: Enterprise organizations, part 1: creating one (GU-69)

Requirements and design approved (2026-12-18), with the gap analysis (design §18) applied. One numbered task at a time, then stop for Rob's review.

## PR 1: the realm and the credential

- [x] 1. Users belong to a realm
  - [x] 1.1 Migration (`AuthDbContext`): `Tenant.ProvisioningStartedAt`; `User.RealmName` with the email index moved to (`RealmName`, `lower("Email")`); `Invitation.Kind` with the filtered unique index for one first-admin invitation per organization (design §3)
  - [x] 1.2 `IUserRepository` email lookups take the realm (null = shared); every caller passes null: `SignInUserResolver`, `InvitationService`, the others found by the compiler (design §2)
  - [x] 1.3 Tests: unit for the realm filter; integration: a shared-realm sign-in with an enterprise pending user's email does not claim it, and a standard organization's invitation to that email creates a separate user
- [x] 2. The provisioning credential
  - [x] 2.1 `GroundUp:Setup:Keycloak:ProvisioningClientId`; the `keycloak-bootstrap` step creates or reuses the master-realm client, keeps exactly `create-realm`, stores `auth.keycloak.provisioning-client-id` and the secret setting `auth.keycloak.provisioning-client-secret` (design §4); new `KeycloakAdminHttpClient` realm-role methods
  - [x] 2.2 `KeycloakOptions` and `KeycloakOptionsSetup` read it; `AdminTokenCache` per credential, two registrations; the startup validator does not require it; Project Tracker names the client
  - [x] 2.3 Tests: the wizard step (unit); Keycloak integration: the client has only `create-realm`, a second run changes nothing, a token from it creates a realm and then manages it (R1), a shared-realm admin token cannot create a realm
- [x] 3. The provisioner
  - [x] 3.1 `IIdentityProviderProvisioner` and its specs in `GroundUp.Auth.Core`; `KeycloakIdentityProviderProvisioner`: realm with the defaults (design §5), SMTP copied without the password (G2), the app client, session update and read, delete (404 is done), 409 on create confirmed as this request's (G4)
  - [x] 3.2 Keycloak integration: a created realm and client read back with every default of Requirements 4 and 5; delete twice; a realm create retried after success
  - [x] 3.3 All suites green
  - **Stop: Rob reviews PR 1. Open the PR.**

## PR 2: creating an enterprise organization

- [x] 4. Settings, addresses, the request
  - [x] 4.1 Seeded definitions: `auth.enterprise.creation`, `max-organizations` (50), `max-per-creator` (1, G6), `password-min-length` (15, 8 to 128), `smtp-password` (secret), `auth.application.public-url` (design §12)
  - [x] 4.2 `OrganizationAddress` (origin, callback, post-logout, the first-admin link) (design §6); `CreateEnterpriseOrganizationDto` and its validator (slug at most 63, G3); `ENTERPRISE_NOT_CONFIGURED`, `ENTERPRISE_LIMIT_REACHED`
  - [x] 4.3 Unit tests
- [ ] 5. `EnterpriseOrganizationService`
  - [ ] 5.1 Creation options; `CreateAsync`: who, configured, validation, the System-row lock and both caps, the Provisioning tenant, realm, client, first admin, Active, then events and email (design §7, G1, G5, G9, G10); the undo stack
  - [ ] 5.2 `InvitationKind.FirstAdmin`: `InvitationFlowHandler` skips the creator check for it; resend, revoke and a new first-admin invitation for System Admins (design §8)
  - [ ] 5.3 Unit tests: every refusal, every undo path, a failing undo, the email only after Active
- [ ] 6. The sweep, the session sync, tags
  - [ ] 6.1 `EnterpriseProvisioningSweeper` (design §9), with the daily comparison of realm session times and password policy
  - [ ] 6.2 `EnterpriseRealmSessionSync` for the session settings and the password length (design §9a, G7)
  - [ ] 6.3 `ScopeNodeInfo.Tags`; `TenantScopeHierarchy` sets `enterprise` and `provisioning` (design §10, G11)
  - [ ] 6.4 Unit tests
- [ ] 7. The API
  - [ ] 7.1 `EnterpriseOrganizationsController` (design §11)
  - [ ] 7.2 API integration (substitute provisioner): status codes and bodies, self-service on and off, both caps, two same-slug requests, a failed client step leaves no row, Provisioning not resolved by host or address; one wiring test through Project Tracker
  - [ ] 7.3 All suites green
  - **Stop: Rob reviews PR 2. Open the PR.**

## PR 3: Project Tracker and the walkthrough

- [ ] 8. The pages
  - [ ] 8.1 The **New enterprise organization** dialog (name, slug suggested with its host shown, first admin's email) on System › Organizations and, when allowed, on the Session page; tags as chips in scope lists; the first-admin invitation panel for System Admins (design §13)
  - [ ] 8.2 `DevSettingsSeeder`: `public-url` `http://localhost:5173`, password length 8, token lifetime 120
  - [ ] 8.3 Vitest for the dialog and the chips
- [ ] 9. Walkthrough material
  - [ ] 9.1 TESTING.md Part 16 "Enterprise organizations" with its Prerequisites, up to the invitation in the Mailbox and its link on the organization's host (Sample data and Diagnostics become 17 and 18); troubleshooting for SMTP with authentication (G2)
  - [ ] 9.2 ARCHITECTURE.md (enterprise organizations, realms on users, the provisioning credential); BUILD_PHASES.md; Jira comment on GU-69; a note on GU-143 (the provisioning client, G8)
  - [ ] 9.3 All suites and e2e green
  - **Stop: Rob walks Part 16. Open the PR.**

## After the last merge

- [ ] 10. Switch to main and pull; tick this list; delete merged branches; GU-69 stays In Progress; next: GU-143, then part 2's spec.
