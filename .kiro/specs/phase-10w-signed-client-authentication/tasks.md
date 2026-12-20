# Tasks: The API proves its identity to Keycloak (GU-143)

Requirements and design approved (2026-12-18), with the gap analysis (design §13) applied. One numbered task at a time, then stop for Rob's review.

## PR 1: keys, signing and rotation (no Keycloak changes)

- [x] 1. The keys table and the database provider
  - [x] 1.1 `GroundUp.Auth.Core`: `ClientKey` entity, `ClientKeyStatus`, `ClientKeyOrigin`, `ClientKeyPurpose`, `ClientKeyAlgorithms`, `ClientKeySettingKeys`, `IClientKeyProvider` and `ProviderKey`, `JsonWebKeyDto`; error codes `CLIENT_KEY_UNAVAILABLE`, `CLIENT_KEY_INVALID` (design §2, §4)
  - [x] 1.2 `IClientKeyRepository`, `ClientKeyRepository`, `ClientKeyConfiguration`; migration `ClientKeys` with the unique `Kid`, the filtered unique Active and New per purpose, the unique `Thumbprint` among non-Retired keys (design §3, G8)
  - [x] 1.3 `ClientKeyMaterial` (generate ES256 and PS256, import PKCS#8 with the checks and conversion messages, JWK, RFC 7638 thumbprint) and `DatabaseClientKeyProvider` (encrypted with `ISettingEncryptionProvider`) (design §4, G9)
  - [x] 1.4 Tests: unit for generate, import accepted and refused, JWK shape, thumbprint, encrypt and decrypt round trip; integration (Postgres) for the indexes: a second Active or New per purpose is refused
- [x] 2. Assertions
  - [x] 2.1 `ActiveClientKeyCache` (per purpose, reload every 60 s, reload on request, decryption failure reported) and `ClientAssertionSigner` (hand-built JWS, `iat` 5 s back, `exp` 60 s, new `jti` every call) (design §5, G3, G6, G7)
  - [x] 2.2 Settings definitions: `auth.client-keys.provider`, `algorithm`, `rotation-days`, `warning-days` (Requirement 1); `AuthOptions`: reload, grace, rotation interval, publish concurrency
  - [x] 2.3 Tests: unit for the claims and header, the signature verifies with the JWK (ES256 and PS256), every call a new `jti`, `CLIENT_KEY_UNAVAILABLE` with no key and with an undecryptable one
- [x] 3. Rotation
  - [x] 3.1 `IClientKeyPublisher` and `ClientKeyTarget` in Core; `ClientKeyRotator` with steps (a) to (d), the conditional updates, the Provisioning purpose's (d) (design §6, G10, G12)
  - [x] 3.2 `ClientKeyRotationSweeper` (setup and publisher guards, daily check, warnings for imported and provisioning keys) (design §6.5, G1, G17)
  - [x] 3.3 Tests: unit with a fake publisher for every state, a target that fails then recovers, a missing realm skipped, two rotators racing on (a) and (c), `immediately`, imported keys never rotated, the warning once a day; integration (Postgres) for two rotators on one database
  - [x] 3.4 All suites green
  - **Stop: Rob reviews PR 1. Open the PR.**

## PR 2: every Keycloak client signs in with the API's key

- [x] 4. Publishing and assertions in Keycloak calls
  - [x] 4.1 `KeycloakClientKeyPublisher` (list targets, publish with signed-JWT authentication and PAR for app clients, read back kids), `KeycloakIssuerCache` (design §6.2, §5)
  - [x] 4.2 Assertions in the code exchange, `AdminTokenCache` and `ProvisioningTokenCache`, with the retry on `invalid_client` (design §5); `KeycloakOptions` without the secrets; the provisioner's configured check (design §9)
  - [x] 4.3 The provisioner creates enterprise app clients with signed-JWT authentication, PAR required and the published keys (Requirement 4.3)
- [x] 5. Setup and the dev realm
  - [x] 5.1 `ISetupClientKeys` in `GroundUp.Core`; `SetupClientKeys` in Auth.Services (first key, provisioning key due or asked for, undecryptable Active key replaced, G3); `keycloak-bootstrap` configures the admin, app and provisioning clients and stores no secret; `replaceProvisioningKey` and `immediately` on the request (design §9)
  - [x] 5.2 The auth seeder removes `auth.keycloak.admin-client-secret` and `provisioning-client-secret` (G16); `realm.json`'s app client confidential with signed JWT; PAR required is set in task 7 (the Keycloak test fixture's clients moved to a test key in task 4, so the suites stay green)
  - [x] 5.3 Dev reset and setup; sign in by hand works (PAR comes in PR 3, so the app client's PAR requirement is set in PR 3, not here)
- [x] 6. Keycloak integration tests
  - [x] 6.1 Client credentials accepted with a published key; refused with an unpublished key, a Retired key, no assertion, `alg: none`, HS256, a reused assertion, and a `client_secret` (design §11, G16)
  - [x] 6.2 A full rotation ES256 → PS256 over the shared realm and two enterprise realms with an assertion at every step and none refused; `immediately`
  - [x] 6.3 The wizard step configures all three clients (read back), is idempotent, replaces the provisioning key on request
  - [x] 6.4 All suites and e2e green
  - **Stop: Rob reviews PR 2. Open the PR.**

## PR 3: PAR

- [x] 7. Pushed authorization requests
  - [x] 7.1 `IIdentityProviderService.PushAuthorizationRequestAsync` and the Keycloak implementation; `AuthUrlBuilderService` pushes and returns the short URL; a PAR failure is `IDP_ERROR` before any redirect (design §10, G13)
  - [x] 7.2 App clients require PAR: `realm.json`, the wizard, the publisher, the provisioner
  - [x] 7.3 Tests: unit (the pushed parameters, the URL); the existing URL tests read the pushed parameters; Keycloak integration: PAR accepted, a plain authorization request refused, the existing Keycloak page tests through PAR; API integration: a PAR failure
  - [x] 7.4 All suites and e2e green
  - **Stop: Rob reviews PR 3. Open the PR.**

## PR 4: administration and the walkthrough

- [x] 8. The admin API and the health check
  - [x] 8.1 `ClientKeyAdministrationService` (list, rotate with `immediately`, import, System Admin only) and `SystemClientKeysController` (design §7, §8)
  - [x] 8.2 `ClientKeysHealthCheck` (table only: no Active key, keys out of step with "run keycloak-bootstrap again", rotation stuck, a key near or past its date) (design §8, G2, G11)
  - [x] 8.3 API integration: System Admin only, no private material in any response, import refusals and the duplicate check, the health states
  - [x] 8.4 Repair after setup (found while writing 10.1: the bootstrap token is refused once setup is complete, so `keycloak-bootstrap` cannot run again for G2, G3 or D10): `KeycloakClientsConfigurator` (GroundUp.Services) shared by the wizard and `POST /api/system/client-keys/repair` (System Admin, a Keycloak master admin's sign-in for that request only, optional `replaceProvisioningKey` and `immediately`); recovery messages point to it; Keycloak integration tests
- [x] 9. Project Tracker
  - [x] 9.1 System › **Sign-in keys**: the list, **Rotate now** (immediately behind a confirmation), **Import a key** with the warning (Requirement 9.4)
  - [x] 9.2 Vitest for the page's helpers; an e2e spec: Sam rotates and every other spec still signs in
  - [x] 9.3 **Repair with Keycloak admin** on the page (the new provisioning key, or the old one removed at once); e2e 17.7
- [x] 10. Walkthrough and docs
  - [x] 10.1 TESTING.md Part 17 "Sign-in keys" (Sample data and Diagnostics become 18 and 19), with recovery by running `keycloak-bootstrap` again (G2)
  - [x] 10.2 ARCHITECTURE.md (signed client authentication, the keys table and providers, rotation, PAR, the master key and backups, G4); BUILD_PHASES.md; Jira comment on GU-143
  - [x] 10.3 All suites and e2e green
  - **Stop: Rob walks Part 17. Open the PR.**
  - Walked 2026-12-19 (Claude in Chrome, Parts 15 to 17 on a reset stack): every step passed; 16.6 skipped (optional). Follow-ups fixed in PR 4: the repair's error codes upper case, the docs on Keycloak's unused internal secret, lists paged in a stable order, an empty secret shown as not set, the replaced-link message.

## After the last merge

- [ ] 11. Switch to main and pull; tick this list; delete merged branches; GU-143 Done; next: GU-69 part 2's spec.
