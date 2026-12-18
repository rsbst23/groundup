# Requirements: The API proves its identity to Keycloak (GU-143)

Every Keycloak client the API uses authenticates with `private_key_jwt` (RFC 7523): the API signs a short assertion with its private key, and Keycloak checks it against the API's public keys. No client secret exists anywhere. Every sign-in sends its authorization request through PAR (RFC 9126), server to server, so the browser carries only a reference that cannot be altered. Keys rotate automatically, can be rotated on demand, can be supplied by the deployment, and live behind a provider interface so a key service (AWS KMS, Azure Key Vault, HashiCorp Vault) can hold them later.

Purpose (Rob): enterprise-grade, FedRAMP-ready sign-in; FIPS-approved algorithms that can be swapped without code changes, ready for post-quantum algorithms when Keycloak supports them.

Today:
- **The app client is public** (shared realm `realm.json`, and every enterprise realm's client from `KeycloakIdentityProviderProvisioner`): `KeycloakIdentityProviderService.ExchangeCodeForTokensAsync` sends the code, `client_id` and the PKCE verifier, with no client authentication.
- **The authorization request goes through the browser:** `AuthUrlBuilderService` builds `/protocol/openid-connect/auth?...` with the redirect, scope, state, nonce, PKCE challenge, `prompt`, `login_hint` and `max_age` in the URL.
- **The admin client** (shared realm, `manage-users`, `manage-clients`, ...) and **the provisioning client** (master realm, only `create-realm`, GU-69) use client secrets, stored encrypted in the settings `auth.keycloak.admin-client-secret` and `auth.keycloak.provisioning-client-secret`, used by `AdminTokenCache` and `ProvisioningTokenCache`.
- Settings secrets are encrypted with AES-GCM under a master key from a file or environment variable (`IMasterKeyProvider`, `GroundUp:MasterKeyPath` / `GroundUp:MasterKey`).

Verified on Keycloak 26.3.5 (spikes, 2026-12-18):
- A confidential client with `clientAuthenticatorType: client-jwt` and its public key inline (`use.jwks.string`, `jwks.string`) accepts an ES256 assertion at the PAR endpoint; the returned `request_uri` opens the login form; with `require.pushed.authorization.requests` a plain authorization request is refused (400); a wrong key and a missing assertion are refused (401).
- The provisioning client (master realm, only `create-realm`) cannot read or update its own client (403), so it cannot publish its own new keys. The admin client has `manage-clients` in the shared realm and can update itself and the app client.

## Decisions (backlog review with Rob, 2026-12-18)

| # | Decision |
|---|---|
| D1 | **Every client, no secrets:** the app client of the shared realm and of every enterprise realm, the shared realm's admin client, and the master-realm provisioning client. The client-secret settings go away. |
| D2 | **Public keys inline in each client** (`jwks.string`), written by the API through the admin API. Keycloak never calls the API: works on-prem, air-gapped, in dev (Keycloak in Docker) and in in-memory integration tests. Rejected: a JWKS URL on the API, which needs a network path from Keycloak to the API. |
| D3 | **One keys table, provider interface:** `AuthClientKeys` holds every key's metadata and public key for any provider; `IClientKeyProvider` creates, signs, gives the public key and deletes. This story ships the **database provider** (the private key encrypted with the existing AES-GCM master key). AWS KMS (GU-147), Azure Key Vault (GU-148) and HashiCorp Vault (GU-149) are later packages on the same interface. |
| D4 | **Algorithms:** ES256 by default, PS256 supported, both FIPS 186-5 approved and allowed by FAPI 2.0. The algorithm is a setting, applied through a rotation, with no code change. ML-DSA (FIPS 204) is a new signer once Keycloak verifies it (GU-145). |
| D5 | **Rotation:** automatic for keys GroundUp generates (default every 90 days), and **Rotate now** for System Admins. |
| D6 | **The deployment may bring its own key:** a System Admin of the deployment (the company running GroundUp, not its end users) imports a key instead of GroundUp generating one. GroundUp never rotates or deletes an **imported key** on its own; it warns that System Admin before the rotation date. (An organization encrypting its data with its own key is GU-150, a different feature.) |
| D9 | **When the API talks to Keycloak:** only at sign-in (PAR, then the code exchange), for admin and provisioning work (admin tokens are cached until they expire), and for the rotation steps. Ordinary requests never call Keycloak: the API checks its own session token in memory. Signing an assertion is local and takes well under a millisecond. The one new cost is the PAR call: one more server-to-server request per sign-in. |
| D10 | **The provisioning client keeps its own key** (Q1): it cannot update its own client in the master realm (403, verified on Keycloak 26.3, including with fine-grained admin permissions enabled on the master realm and a permission to manage only itself). Its key is rotated when the setup wizard's `keycloak-bootstrap` step runs again (an operator signs in to the master realm), with warnings as for imported keys. Every other client rotates automatically. |
| D11 | **Rotation every 90 days** (Q2) and **import through the API and the System page** (Q3), the page warning that the key must come from a secure source. |
| D7 | **PAR required** on every app client. PKCE, state, nonce, `prompt`, `login_hint` and `max_age` keep working, sent through PAR instead of the URL. |
| D8 | **Out of scope:** sender-constrained tokens (DPoP, mTLS): the browser never holds identity provider tokens. A client-secret fallback for providers without `private_key_jwt` (AWS Cognito): when needed. |

## Requirements

### Requirement 1: Settings

1. `auth.client-keys.provider` (System): the key provider for new keys; `database` (default) is the only value until a provider package registers another. A value with no registered provider makes key creation fail with a clear error and a Warning, and leaves the active key in use.
2. `auth.client-keys.algorithm` (System): `ES256` (default) or `PS256`. A change applies at the next rotation; it never invalidates the active key.
3. `auth.client-keys.rotation-days` (System): the age at which a generated key is replaced automatically; default 90, range 7 to 365.
4. `auth.client-keys.warning-days` (System): how many days before the rotation date of a key GroundUp cannot rotate itself (an imported key, the provisioning client's key) it starts warning; default 14.
5. All are setting definitions with descriptions, editable by System Admins only.
6. `auth.keycloak.admin-client-secret` and `auth.keycloak.provisioning-client-secret` are removed, definitions and stored values.

### Requirement 2: Keys

1. A key has: its key id (`kid`, random, not derived from the key), provider, the provider's reference to the key (for the database provider, the private key encrypted with the master key), algorithm, public key (JWK), status, origin (Generated or Imported), purpose (the Keycloak clients, or the provisioning client, D10), created, activated and retired times, and a rotation date.
2. Statuses: **New** (published to Keycloak, not used to sign), **Active** (used to sign; exactly one per purpose at a time), **Retiring** (still published, no longer used to sign), **Retired** (removed from every client). Retired rows are kept for the audit trail; for the database provider their private key is erased.
3. A generated key uses the algorithm setting: ES256 is P-256; PS256 is RSA with a 3072-bit modulus.
4. Private key material never appears in logs, responses, error messages, traces or exports. Logs name keys by `kid`.

### Requirement 3: Client assertions

1. Every call to a Keycloak token or PAR endpoint by the API authenticates with `client_assertion_type=urn:ietf:params:oauth:client-assertion-type:jwt-bearer` and a `client_assertion` signed with the Active key: `iss` and `sub` the client id, `aud` the realm's issuer, a unique `jti`, `iat` and `exp` 60 seconds later, the header's `kid` and `alg` the key's.
2. This covers the code exchange (app client, shared and enterprise realms), PAR (app client), and client credentials for the admin client (shared realm) and the provisioning client (master realm).
3. With no Active key (a fresh install before setup, or a provider failure), calls fail with a clear error (`CLIENT_KEY_UNAVAILABLE`, 503 to the caller), a Warning in the log, and the health check unhealthy.

### Requirement 4: Keycloak clients

1. Every client the API uses is confidential, with signed-JWT client authentication and the published keys (every New, Active and Retiring key) inline.
2. App clients (shared realm and every enterprise realm) require PAR, PKCE S256 and the authorization code flow only, as today.
3. A new enterprise realm's app client (GU-69) is created with the keys published at that moment.
4. The API keeps every client's published keys in step with the table: on each rotation step, and in the daily realm check GU-69 added (`EnterpriseRealmCheckIntervalHours`), which now covers the shared realm's clients as well as the enterprise realms.
5. A client that cannot be updated (Keycloak down, a realm missing) is retried; the rotation does not advance past a step until every client has it (Requirement 5.2).

### Requirement 5: Rotation

1. **Automatic:** when the Active key of the Keycloak clients is a generated key older than `rotation-days`, the API starts a rotation. Checked by a background run (like the GU-69 sweeps) on every instance; one rotation at a time across instances.
2. **Steps:** (a) create a New key with the provider and algorithm settings; (b) publish it to every client; (c) once every client has it, make it Active and the old Active key Retiring; (d) after a grace period longer than an assertion's lifetime and the instances' key reload interval (design decides the numbers), remove the Retiring key from every client and mark it Retired.
3. No sign-in fails because of a rotation, with any number of API instances: an instance still signing with the old key is accepted while that key is Retiring.
4. **Rotate now** (System Admins): starts a rotation at once. With **immediately** (for a compromised key), step (d) removes the old key without waiting; sign-ins in flight on other instances may fail once, and the API logs that it happened.
5. **Changing the algorithm or the provider** takes effect through a rotation: the New key is created with the new settings; the old key keeps working until it is Retiring.
6. **Imported keys** (Requirement 6) **and the provisioning client's key** (D10) are not rotated automatically. From `warning-days` before their rotation date, GroundUp logs a daily Warning, the health check reports degraded, and the System page shows it. After the date it keeps signing (an outage is worse than an overdue key) and keeps warning.
7. Every rotation step is logged at Information with the `kid`s involved; failures at Warning.

### Requirement 6: Bringing the deployment's own key

1. A System Admin imports a private key (PEM, PKCS#8) through the API. It is accepted only if it is P-256 (ES256) or RSA with at least 3072 bits (PS256); otherwise 400 with the reason.
2. The imported key becomes a New key of origin Imported and goes through steps (b) to (d) of Requirement 5.2, replacing the Active key.
3. GroundUp never deletes an imported key from a key service; for the database provider, retiring it erases GroundUp's encrypted copy.
4. The import request and response are never logged with the key; the response carries the key's `kid`, algorithm and public key only.
5. Registering an existing key in a key service by its id (instead of importing material) is part of each provider story (GU-147 to GU-149); the table and statuses already allow it.

### Requirement 7: PAR

1. `AuthUrlBuilderService` pushes the authorization request (everything it puts in the URL today) to the realm's PAR endpoint with a client assertion, and returns the authorization URL with only `client_id` and `request_uri`.
2. Every sign-in path uses it: sign-in, sign-up, forced sign-in, invitation and join-link acceptance, and later the enterprise host (GU-69 part 2).
3. If the PAR call fails, the sign-in fails as other identity provider errors do today (`IDP_ERROR`, back to the return URL with `error=IDP_ERROR` when there is one), and nothing is redirected to Keycloak.
4. The authorization request parameters, the `request_uri` and the assertion never appear in logs or spans (GU-123's rule for query strings extends to these bodies).

### Requirement 8: Setup

1. The setup wizard's `keycloak-bootstrap` step, signed in to Keycloak's master realm once as today, creates the first key (or uses an imported one if present) and configures the admin client, the provisioning client and the shared realm's app client as Requirement 4 says, with the current published keys. The app client must already exist (named in the identity provider step, created by the realm import in dev); the wizard updates it and does not create it (creating it is GU-107).
2. The step stays idempotent: a second run brings every client back to the configuration and keys of the table.
3. The provisioning client has its own key (D10): the step creates it on the first run, and replaces it when it is due (from `warning-days` before its rotation date) or when the operator asks: it publishes the new key next to the old one and makes the new one Active, so instances still signing with the old key keep working. The API cannot remove the old key from that client itself, so the old key stays published (its private key erased by GroundUp after the grace period) until the next run of the step removes it. For a compromised provisioning key, the step's **immediately** option removes the old key in the same run.
4. Project Tracker's `realm.json` makes the app client confidential with signed-JWT authentication and PAR required, without keys (the wizard adds them). A dev reset and setup gives a working stack.

### Requirement 9: Administration

1. `GET /api/system/client-keys`: every key's `kid`, provider, algorithm, status, origin, dates and public key (never private material); and whether every client has the published keys.
2. `POST /api/system/client-keys/rotate` (optional `immediately`) and `POST /api/system/client-keys/import` (Requirement 6).
3. System Admin only, enforced in the service (SDK-first); each call is logged with the caller's id.
4. Project Tracker: a System › **Sign-in keys** page with the list, **Rotate now** (with the immediate option behind a confirmation) and **Import a key**.

### Requirement 10: Health and observability

1. A health check reports unhealthy with no Active key, degraded when a rotation is stuck (a client not updated for longer than a set time) or a key GroundUp cannot rotate itself is near or past its rotation date.
2. Rotation, publishing and key failures are logged with `kid`s and realm names; spans for the Keycloak calls carry no bodies.

### Requirement 11: Tests

1. **Unit:** the assertion's claims and signature for ES256 and PS256; the rotation steps and statuses; the import checks; settings validation.
2. **Integration with a real Keycloak** (the existing Testcontainers fixture): an assertion signed with a published key is accepted at the token endpoint (client credentials) and at PAR; a key not published, a Retired key and no assertion are refused; a rotation from ES256 to PS256 across the shared realm and two enterprise realms with no refused assertion at any step; the wizard step configures all three clients and is idempotent.
3. **API integration** (mock identity provider): the admin endpoints (System Admin only, never private material), the import checks, the health check states.
4. **e2e:** every existing spec passes with PAR and confidential clients (every sign-in goes through them).
5. All existing suites stay green; no test depends on order or fixed ports.

## Out of scope

- Key service providers (GU-147 to GU-149), ML-DSA (GU-145), FIPS mode and its test run (GU-144), customer-managed keys for data (GU-150).
- GroundUp's own session tokens (HMAC-SHA256 with a configured secret): unchanged; GU-144 reviews how that secret is held.
- Signed or encrypted request objects (JAR, RFC 9101) inside PAR: PAR is server to server already.
- DPoP and mTLS (D8).

## Questions for Rob

Answered: Q1 (D10, after the spike), Q2 and Q3 (D11).
