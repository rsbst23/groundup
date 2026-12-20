# Design: The API proves its identity to Keycloak (GU-143)

Requirements: `requirements.md` (approved 2026-12-18). This document says where the code lives, what each piece does, and in what order it is built.

## 1. The pieces at a glance

```
            ┌──────────────── GroundUp.Auth.Services ────────────────┐
 sign-in ──►│ AuthUrlBuilderService ──PAR──┐                          │
 callback ─►│ flow handlers ──code exchange┤                          │
            │                              ▼                          │
            │                 IIdentityProviderService (Keycloak)     │
            │                              │ needs an assertion       │
            │                              ▼                          │
            │  ClientAssertionSigner ──► ActiveClientKeyCache          │
            │          │                     │ (reloads every 60 s)    │
            │          ▼                     ▼                          │
            │  IClientKeyProvider       IClientKeyRepository ──► AuthClientKeys table
            │  (database provider)                                     │
            │                                                          │
            │  ClientKeyRotationSweeper ──► ClientKeyRotator ──► IClientKeyPublisher (Keycloak)
            │  ClientKeyAdministrationService (list, rotate, import)   │
            └──────────────────────────────────────────────────────────┘
```

- **Signing** happens in the API's memory (database provider) or in a key service (later providers). Nothing else knows which.
- **Publishing** writes the public keys into every Keycloak client. Only `ClientKeyRotator` decides what is published; `IClientKeyPublisher` (Keycloak) only writes and reads back.
- **Rotation** is a small state machine on the key rows, advanced by a background run and by **Rotate now**. Every step is idempotent, so several instances can run it.

## 2. Where the code lives

Following the layering rules (`LayerRulesTests`):

| Project | New or changed |
|---|---|
| `GroundUp.Core` | `Abstractions/ISetupClientKeys.cs`: the seam the setup wizard uses (§9). |
| `GroundUp.Auth.Core` | `Entities/ClientKey.cs`; `Enums/ClientKeyStatus.cs`, `ClientKeyOrigin.cs`, `ClientKeyPurpose.cs`; `ClientKeyAlgorithms.cs` (`ES256`, `PS256`); `ClientKeySettingKeys.cs`; `Abstractions/IClientKeyProvider.cs` with its records; `Abstractions/IClientKeyPublisher.cs`; DTOs `ClientKeyDto`, `ClientKeysOverviewDto`, `RotateClientKeysDto`, `ImportClientKeyDto`; error codes `CLIENT_KEY_UNAVAILABLE`, `CLIENT_KEY_INVALID`. |
| `GroundUp.Auth.Data.Abstractions` | `IClientKeyRepository`. |
| `GroundUp.Auth.Repositories` | `ClientKeyRepository`. |
| `GroundUp.Auth.Data.Postgres` | `ClientKeyConfiguration`; migration `ClientKeys`. |
| `GroundUp.Auth.Services` | `ClientKeys/`: `DatabaseClientKeyProvider`, `ClientKeyMaterial` (generate, import, JWK), `ClientAssertionSigner`, `ActiveClientKeyCache`, `ClientKeyRotator`, `ClientKeyRotationSweeper`, `ClientKeyAdministrationService` (+ interface), `ClientKeysHealthCheck`, `SetupClientKeys` (implements `ISetupClientKeys`); settings seeded with the other auth settings; `AuthUrlBuilderService` uses PAR. |
| `GroundUp.Auth.Keycloak` | `KeycloakClientKeyPublisher`; assertions in `KeycloakIdentityProviderService` (code exchange, PAR), `AdminTokenCache` and `ProvisioningTokenCache`; `KeycloakIssuerCache` (the audience, §5); the provisioner creates app clients with signed-JWT authentication, PAR and the published keys; `KeycloakOptions` loses both secrets. |
| `GroundUp.Auth.Api` | `SystemClientKeysController` (`/api/system/client-keys`). |
| `GroundUp.Services` (setup) | `keycloak-bootstrap` configures the three clients with keys from `ISetupClientKeys` instead of reading secrets. |
| Project Tracker | `realm.json` (app client confidential, PAR); System › **Sign-in keys** page. |

`IClientKeyProvider` is in `GroundUp.Auth.Core`, so a provider package (`GroundUp.Auth.Keys.AwsKms`, GU-147) depends only on Core, like `GroundUp.Auth.Keycloak` implements Core's `IIdentityProviderProvisioner`.

## 3. The keys table

`AuthClientKeys` (entity `ClientKey : BaseEntity, IAuditable`):

| Column | Type | Notes |
|---|---|---|
| `Id` | uuid | UUID v7, the row id |
| `Kid` | varchar(64), unique | random 128 bits, base64url; what Keycloak and logs see |
| `Purpose` | int | `KeycloakClients` (0): the admin client and every app client; `Provisioning` (1): the master-realm provisioning client (D10) |
| `Provider` | varchar(64) | `database` |
| `ProviderReference` | text, null | the provider's handle. Database provider: the PKCS#8 private key, base64, encrypted with `ISettingEncryptionProvider` (AES-GCM, the master key). Null once Retired (erased). A key service: its key id or ARN |
| `Algorithm` | varchar(16) | `ES256` or `PS256` |
| `PublicJwk` | text | the public JWK (JSON), with `kid`, `alg`, `use: sig` |
| `Status` | int | `New`, `Active`, `Retiring`, `Retired` |
| `Origin` | int | `Generated`, `Imported` |
| `RotationDueAt` | timestamptz | created + `rotation-days` |
| `Thumbprint` | varchar(64) | RFC 7638 thumbprint of the public key; unique among keys that are not Retired (G8) |
| `PublishedAt` | timestamptz, null | when every client was verified to have it (§6) |
| `LastVerifiedAt`, `TargetsBehind` | timestamptz, int | on the Active key: the last verify pass and how many clients were behind (G11) |
| `ActivatedAt`, `RetiringAt`, `RetiredAt` | timestamptz, null | the status changes |
| `CreatedAt`, `CreatedBy`, `UpdatedAt`, `UpdatedBy` | | `IAuditable` |

Indexes:
- unique on `Kid`;
- **filtered unique on `Purpose` where `Status = Active`**, and **where `Status = New`**: at most one Active and one New key per purpose, enforced by the database. This is what makes rotation safe without a long lock (§6.4).

Rows are never deleted: Retired rows stay as the audit trail, without key material.

## 4. Key providers

```csharp
public interface IClientKeyProvider
{
    string Name { get; }                                   // "database"
    Task<ProviderKey> CreateAsync(string algorithm, CancellationToken ct);
    Task<ProviderKey> ImportAsync(ReadOnlyMemory<byte> pkcs8, string algorithm, CancellationToken ct);
    Task<byte[]> SignAsync(string providerReference, string algorithm, ReadOnlyMemory<byte> data, CancellationToken ct);
    Task EraseAsync(string providerReference, ClientKeyOrigin origin, CancellationToken ct);
}

public sealed record ProviderKey(string ProviderReference, JsonWebKeyDto PublicJwk);
```

- `SignAsync` returns the signature in JWS form: for ES256 the 64-byte `r‖s` (IEEE P1363), for PS256 the RSA-PSS signature (SHA-256, salt length 32). A key service that returns DER (KMS) converts.
- `EraseAsync` for the database provider clears nothing outside the row (the row's reference is set to null by the rotator). A key-service provider schedules deletion of a key GroundUp created, and never touches an imported or registered one.
- Providers are registered by name (`services.AddClientKeyProvider<T>()`); `auth.client-keys.provider` picks the one for **new** keys. An existing key is always signed by the provider in its row, so switching provider is a rotation.
- `ImportAsync` is optional for key services (registering an existing key by id is each provider story's own method).

**Database provider** (`DatabaseClientKeyProvider`):
- ES256: `ECDsa.Create(ECCurve.NamedCurves.nistP256)`; PS256: `RSA.Create(3072)`.
- The private key is exported as PKCS#8 and encrypted with `ISettingEncryptionProvider.Encrypt` (AES-GCM under the master key). The decrypted key is kept only in `ActiveClientKeyCache` (§5), never logged.
- Import: `ImportPkcs8PrivateKey`; accepted only for P-256 or RSA ≥ 3072 bits (`CLIENT_KEY_INVALID` otherwise, saying why); the algorithm follows the key (P-256 → ES256, RSA → PS256).

## 5. Assertions

`ClientAssertionSigner.CreateAsync(ClientKeyPurpose purpose, string clientId, string audience)`:
1. Gets the Active key of the purpose from `ActiveClientKeyCache` (or `CLIENT_KEY_UNAVAILABLE`).
2. Builds the JWS by hand (header `{alg, kid, typ: "JWT"}`; claims `{iss: clientId, sub: clientId, aud: audience, jti: <random>, iat: now - 5 s, exp: iat + 60}`, G7; every call signs a new one, G6), base64url, and asks the key's provider to sign `header.payload`.
3. Returns the compact JWS.

It is built by hand rather than with `JwtSecurityTokenHandler` because the provider signs raw bytes (a key service never hands out the key).

**`ActiveClientKeyCache`** (singleton): per purpose, the Active key's row and, for the database provider, the loaded `ECDsa`/`RSA`. Reloaded from the table every 60 seconds (`AuthOptions.ClientKeyReloadSeconds`), and at once when a Keycloak call answers `invalid_client` (a key just rotated on another instance), then the call is retried once.

**The audience** is the realm's issuer as Keycloak reports it to the API: `KeycloakIssuerCache` reads `{InternalBaseUrl}/realms/{realm}/.well-known/openid-configuration` once per realm (cached for the process, refreshed on `invalid_client`) and uses its `issuer`. Keycloak checks the audience against the issuer it computes for that request, so this is right whether the API reaches Keycloak by its public name or an internal one (`http://keycloak:8080` in Docker).

**Where assertions are used** (all with `client_assertion_type=urn:ietf:params:oauth:client-assertion-type:jwt-bearer`):

| Call | Client | Purpose |
|---|---|---|
| PAR (`.../ext/par/request`) | app client of the realm | KeycloakClients |
| Code exchange (`.../token`, `authorization_code`) | app client of the realm | KeycloakClients |
| Admin token (`.../token`, `client_credentials`) in `AdminTokenCache` | admin client, shared realm | KeycloakClients |
| Provisioning token in `ProvisioningTokenCache` | provisioning client, master realm | Provisioning |

The admin and provisioning tokens stay cached until they expire, as today; only fetching one needs an assertion.

## 6. Rotation

### 6.1 Targets

A **target** is one Keycloak client that must carry a purpose's published keys:
- KeycloakClients: the shared realm's admin client and app client, and the app client of every enterprise realm (organizations Active or Provisioning whose realm exists).
- Provisioning: the master-realm provisioning client (written only by the setup wizard, D10).

The published set of a purpose is every key in New, Active or Retiring.

### 6.2 `IClientKeyPublisher` (Keycloak)

```csharp
public interface IClientKeyPublisher
{
    Task<IReadOnlyList<ClientKeyTarget>> ListTargetsAsync(IReadOnlyList<string> enterpriseRealms, CancellationToken ct);
    Task<OperationResult> PublishAsync(ClientKeyTarget target, IReadOnlyList<JsonWebKeyDto> keys, CancellationToken ct);
    Task<OperationResult<IReadOnlySet<string>>> ReadPublishedKidsAsync(ClientKeyTarget target, CancellationToken ct);
}
```

`PublishAsync` reads the client, sets `clientAuthenticatorType: client-jwt`, `publicClient: false`, attributes `use.jwks.url: false`, `use.jwks.string: true`, `jwks.string: {"keys":[...]}`, and for app clients `require.pushed.authorization.requests: true`; then writes it back (Keycloak's PUT replaces the representation, so it is read first). Shared realm clients use the admin client's token; enterprise realms the provisioning client's (it administers the realms it created). A client that does not exist (an enterprise realm still being provisioned) is reported as not current, not as an error.

`token.endpoint.auth.signing.alg` is **left unset**, so a client accepts an assertion in any algorithm whose key it carries: during a switch from ES256 to PS256 both keys are published and both work. Keycloak's `client-jwt` authenticator verifies only with the client's public keys, so this does not open HMAC or `none` (an integration test proves both are refused, §11).

### 6.3 The steps

`ClientKeyRotator.AdvanceAsync(purpose)` does whatever the current state needs, then returns:

| State | Action |
|---|---|
| A rotation is due (Active generated key past `RotationDueAt`), or requested, and no New key | **(a)** create a New key with the provider and algorithm settings (insert; the unique index rejects a second one: another instance won, carry on with its key). |
| A New key with `PublishedAt` null | **(b)** publish the set to every target, then **verify**: list the targets afresh and read each one's kids. When every target has the New key, set `PublishedAt`. Otherwise stop; the next run retries. |
| A New key with `PublishedAt` set | **(c)** in one transaction: Active → Retiring (`RetiringAt` now), New → Active (`ActivatedAt` now). |
| A Retiring key whose `RetiringAt` is older than the grace period (or `immediately`) | **(d)** publish the set without it, verify every target no longer has it, then Retiring → Retired, `ProviderReference` erased (`EraseAsync` for key services). For the Provisioning purpose only the erase happens; the next wizard run removes it from the client and marks it Retired (G10). |
| A purpose with no key at all (KeycloakClients) | create and activate a key at once (first start, or after a reset); publishing follows in (b) of the next rotation and in the daily check. Normally the setup wizard does this (§9). |

**Grace period** (`AuthOptions.ClientKeyRetiringGraceMinutes`, default 15): longer than the cache reload (60 s) plus an assertion's life (60 s) plus clock skew, so no instance is still signing with a key that is about to be removed.

### 6.4 Several instances

No step holds a lock across Keycloak calls:
- (a) and (c) are guarded by the filtered unique indexes and by conditional updates (`UPDATE ... WHERE Status = New AND Id = @id`), so two instances cannot create two New keys or activate twice.
- (b) and (d) are idempotent: every instance writes the set it reads from the table just before each write. A slow write of an older set can briefly re-add a removed key; the verify pass of (d) catches it (it reads back after writing), and the daily check corrects any later drift.

### 6.5 The background run

`ClientKeyRotationSweeper` (hosted service, like `EnterpriseProvisioningSweeper`), every 5 minutes (`AuthOptions.ClientKeyRotationIntervalMinutes`), as a `BackgroundRun`:
0. Does nothing before `keycloak-bootstrap` is complete or when no `IClientKeyPublisher` is registered (G1, G17). Publishes to at most 4 clients at a time (`AuthOptions.ClientKeyPublishConcurrency`, G5).
1. `AdvanceAsync(KeycloakClients)` until it stops making progress.
2. Once a day (`EnterpriseRealmCheckIntervalHours`, shared with GU-69's realm check): publish and verify the current set on every target, even with no rotation in progress (a realm created while Keycloak was down, a client changed by hand).
3. Warnings (Requirement 5.6) for imported keys and the provisioning key within `warning-days` of `RotationDueAt`: one Warning per key per day.

### 6.6 Rotate now

`ClientKeyAdministrationService.RotateAsync(immediately)` (System Admin):
- refuses if a rotation is already in progress (409 `CONFLICT`, with the New key's kid);
- runs (a), (b), (c) inline, with a time limit (60 s); returns the overview (§8) with the New key Active, or still New when some target could not be verified yet (the background run continues);
- with `immediately`, runs (d) inline too, without the grace period, and logs a Warning that sign-ins in flight on other instances may fail once.

Changing `auth.client-keys.algorithm` or `auth.client-keys.provider` does nothing by itself; the next rotation (automatic or **Rotate now**) uses them.

## 7. Importing a key

`ClientKeyAdministrationService.ImportAsync(pem)` (System Admin):
- accepts PEM `PRIVATE KEY` (PKCS#8) only; parses, checks curve or size (§4), and refuses anything else with `CLIENT_KEY_INVALID`;
- refuses when a rotation is in progress (409);
- inserts it as the New key (Origin Imported, `RotationDueAt` = now + `rotation-days`), then runs (b) and (c) like **Rotate now**;
- the request body is never logged (the controller is excluded from request-body logging; there is none today, and a test pins it), and the response has the kid, algorithm and public JWK only.

The automatic rotation (§6.3 first row) applies only to **generated** Active keys. When the Active key is imported, the background run warns instead (§6.5). A System Admin ends that by importing the next key or by **Rotate now**, which goes back to a generated key.

## 8. Administration API

`SystemClientKeysController` (`/api/system/client-keys`, thin, like the other System controllers):

| Endpoint | Body | Result |
|---|---|---|
| `GET /api/system/client-keys` | | `ClientKeysOverviewDto` |
| `POST /api/system/client-keys/rotate` | `{ immediately: bool }` | `ClientKeysOverviewDto` |
| `POST /api/system/client-keys/import` | `{ privateKeyPem: string }` | `ClientKeysOverviewDto` |
| `POST /api/system/client-keys/repair` | `{ masterAdminUsername, masterAdminPassword, replaceProvisioningKey, immediately }` | `ClientKeysOverviewDto` |

`ClientKeysOverviewDto`: `keys` (each `ClientKeyDto`: kid, purpose, provider, algorithm, status, origin, createdAt, activatedAt, retiringAt, retiredAt, rotationDueAt, publicJwk), `rotationInProgress`, `lastVerifiedAt`, `targetsBehind` (how many clients did not have the latest set at the last check).

The service checks System Admin (as `EnterpriseOrganizationService` does: `IPermissionService.IsSystemAdminAsync`), so SDK callers get the same rule; 403 `SYSTEM_ADMIN_REQUIRED` otherwise. Each call logs the caller's id and the kids involved.

## 9. Setup

The wizard (`SetupWizardService.BootstrapKeycloakAsync`, `GroundUp.Services`) cannot reference the auth module, so it uses `ISetupClientKeys` from `GroundUp.Core`:

```csharp
public interface ISetupClientKeys
{
    // The KeycloakClients set (creating and activating the first key when there is none),
    // and the provisioning client's set (creating its key, or a New one when it is due or asked for).
    Task<SetupClientKeySets> PrepareAsync(bool replaceProvisioningKey, CancellationToken ct);
    // After the wizard wrote them: activates a New provisioning key; with `immediately`, retires the old one.
    Task CompleteAsync(bool immediately, CancellationToken ct);
}
public sealed record SetupClientKeySets(string ClientsJwks, string ProvisioningJwks);
```

`keycloak-bootstrap` then, with the master admin token it already gets:
1. admin client: created or reused as today, its roles checked as today, and configured for signed JWT with `ClientsJwks` (no secret read);
2. app client of the shared realm (must exist, Requirement 8.1): signed JWT, PAR required, `ClientsJwks`;
3. provisioning client: as today (only `create-realm`), signed JWT, `ProvisioningJwks`;
4. `CompleteAsync`.

The step stores no secret. `auth.keycloak.admin-client-id` and `auth.keycloak.provisioning-client-id` stay. The request gains `replaceProvisioningKey` and `immediately` (both default false). The provisioning key's old entry stays on that client until the next run (Requirement 8.3).

If `ISetupClientKeys` is not registered (an app using the wizard without the auth module), the step fails with a clear message: Keycloak clients need the auth module.

**Removing the secrets:** the wizard no longer defines or writes `auth.keycloak.admin-client-secret` and `auth.keycloak.provisioning-client-secret`; an auth seeder deletes both definitions and their values when present. `KeycloakOptions.AdminClientSecret` and `ProvisioningClientSecret` go; the provisioner counts as configured when the provisioning client id is set and a provisioning key is Active.

## 10. PAR

`IIdentityProviderService` gains:

```csharp
Task<OperationResult<PushedAuthorizationRequest>> PushAuthorizationRequestAsync(
    string realm, IReadOnlyDictionary<string, string> parameters, CancellationToken ct = default);
public sealed record PushedAuthorizationRequest(string RequestUri, int ExpiresInSeconds);
```

`AuthUrlBuilderService` builds the same parameters as today (response type, client id, redirect URI, scope, state, nonce, PKCE challenge, `prompt`, `login_hint`, `max_age`), pushes them, and returns `{PublicBaseUrl}/realms/{realm}/protocol/openid-connect/auth?client_id={id}&request_uri={uri}`. A PAR failure returns 502 `IDP_ERROR` before any redirect; the existing callers already map an `AuthUrlResult` failure to their responses, and the sign-in flow state is not created (it is created after the URL is built today; checked in tasks).

Found while building it (Keycloak 26.3, pinned by `KeycloakPushedAuthorizationTests`):
- A pushed `prompt=create` is ignored: the login form opens, not registration. For a sign-up the URL also carries `prompt=create` next to `request_uri`; it only chooses the form, and the pushed request says the same. `prompt=login`, `login_hint` and `max_age` work when pushed.
- A refused assertion at the PAR endpoint is 401 `invalid_request` ("Authentication failed."), not `invalid_client`. The retry after a rotation (§5) treats any 401 from these endpoints as a refused client (RFC 6749 §5.2), and a 400 with `invalid_client` as before.
- A plain authorization request to a client that requires PAR is sent back to the redirect URI with `error=invalid_request`.
- A failure before the push (no usable key) keeps its own code (503 `CLIENT_KEY_UNAVAILABLE`); a refused or unreachable push is 502 `IDP_ERROR`.

The `request_uri` lives 60 seconds at Keycloak and is used once, so a person who waits more than a minute on our page before Keycloak loads gets Keycloak's "expired" page; the sign-in buttons build the URL when clicked, so this does not happen in normal use.

## 11. Tests

- **Unit:** `ClientKeyMaterial` (generate, import accepted and refused, JWK shape); `ClientAssertionSigner` (claims, header, signature verifies with the JWK for ES256 and PS256); `ClientKeyRotator` with a fake publisher (every state of §6.3, a target that fails, two instances racing on (a) and (c), `immediately`, imported keys not rotated); settings validation; `AuthUrlBuilderService` with a substitute PAR (the parameters pushed, the URL returned; the existing URL tests move to the pushed parameters).
- **Integration, real Keycloak** (the Testcontainers fixture, Keycloak 26.3):
  - client credentials and PAR accepted with a published key; refused with an unpublished key, a Retired key, no assertion, an `alg: none` assertion and an HS256 assertion;
  - a full rotation ES256 → PS256 over the shared realm and two enterprise realms, with an assertion sent at every step and none refused;
  - `immediately` removes the old key from every client;
  - the wizard step configures all three clients (read back), is idempotent, and replaces the provisioning key on request;
  - the existing Keycloak tests (`KeycloakInvitationPagesTests` and others that open Keycloak pages) go through PAR.
- **API integration** (mock identity provider): the three endpoints (System Admin only, no private material in any response, import refusals), the health check states, a PAR failure gives `IDP_ERROR`; the existing tests that read `prompt`, `login_hint` and `max_age` from the URL read them from the mock's pushed parameters.
- **e2e:** all specs, unchanged, on a reset stack (every sign-in uses PAR and a confidential client).
- **Architecture:** `LayerRulesTests` and `LogTemplateRulesTests` (no placeholder named `PrivateKey`, `Pem`, `Assertion`) stay green.

## 12. Build order (PRs)

| PR | Tasks | What it delivers | Keycloak changes |
|---|---|---|---|
| 1 | 1–3 | The table, the database provider, assertions, the rotation state machine with a fake publisher, the settings | none |
| 2 | 4–6 | `KeycloakClientKeyPublisher`, assertions in every Keycloak call, the provisioner's app clients, the wizard, `realm.json`, the secrets removed, Keycloak integration tests | every client becomes confidential |
| 3 | 7 | PAR in `AuthUrlBuilderService`, the test updates | app clients require PAR |
| 4 | 8–10 | The admin API, the health check, the System › Sign-in keys page, TESTING.md, ARCHITECTURE.md, Jira | none |

PR 2 needs a dev reset and setup (the clients change). Each PR stays near 10 to 15 files; PR 1 may split in two if the rotator grows.

## 13. Gap analysis (2026-12-18)

Spike on Keycloak 26.3 for this analysis: after `jwks.string` changes, a newly published key works at once and a **removed key is refused at once** (Keycloak does not keep using removed keys from a cache), so step (d) and `immediately` take effect immediately; `alg: none` is refused; **an assertion used twice is refused** ("Token reuse detected"); a 10-minute assertion is accepted (Keycloak sets no maximum by default, so the 60 seconds are ours).

| # | Gap | Resolution |
|---|---|---|
| G1 | **Before setup** there is no Keycloak configuration and no key; the background run and the signer would fail noisily. | The sweeper does nothing until `keycloak-bootstrap` is complete (`SetupPreconditions`), and does nothing when no `IClientKeyPublisher` is registered (apps or tests without the Keycloak module). The signer returns `CLIENT_KEY_UNAVAILABLE` quietly before setup. |
| G2 | **Keys out of step with Keycloak** (the Active key is not on the admin client): the admin token cannot be fetched, so the API cannot publish its way out (it needs that token to publish). Causes: a database restored from an older backup, Keycloak restored, a client changed by hand. | The way out is the setup wizard's `keycloak-bootstrap` step, which signs in with the master admin and republishes everything (it is idempotent). The health check reports unhealthy with "keys out of step with Keycloak: run keycloak-bootstrap again", and TESTING.md and ARCHITECTURE.md say so. |
| G3 | **The master key changes or is lost:** encrypted private keys cannot be decrypted, so there is no usable Active key (and G2 follows). | `ActiveClientKeyCache` reports a decryption failure as `CLIENT_KEY_UNAVAILABLE` with a clear Error log. `ISetupClientKeys.PrepareAsync` treats an Active key it cannot decrypt as missing: it creates a new generated key and activates it at once, and the wizard publishes it with the master admin token. The old row is marked Retired. |
| G4 | **Backups** hold the encrypted private keys. | They are useless without the master key, which must never be stored with the database or its backups (ARCHITECTURE.md, with the master key notes). |
| G5 | **Hundreds of enterprise realms:** each publish is a read and a write per client, plus a read to verify. | At most 4 clients at a time (`AuthOptions.ClientKeyPublishConcurrency`), with a timeout per call. 300 realms take well under a minute per step, every 90 days and once a day for the check. |
| G6 | **Retries reuse an assertion** (Keycloak refuses reuse). | Every attempt, including the retry after `invalid_client` (§5), signs a new assertion with a new `jti`. Tested. |
| G7 | **Clock skew** between the API and Keycloak: an `iat` in Keycloak's future or an `exp` already past. | `iat` is set 5 seconds in the past and `exp` 60 seconds after `iat`. Deployments run NTP (documented); a skew error is logged with Keycloak's message. |
| G8 | **Imported key duplicates:** the same key imported twice, or the Active key imported again. | Refused (`CLIENT_KEY_INVALID`, "this key is already in use"), by comparing the RFC 7638 thumbprint of the public key with every key that is not Retired. A `Thumbprint` column (unique among non-Retired keys) holds it. |
| G9 | **Import formats:** encrypted PKCS#8 (`ENCRYPTED PRIVATE KEY`) and SEC1 (`EC PRIVATE KEY`) are common. | Refused with a message that says how to convert (`openssl pkcs8 -topk8 -nocrypt`). The body is limited to 16 KB. |
| G10 | **The provisioning key's old entry** stays on the provisioning client (the API cannot remove it, D10), so step (d) cannot "verify it is gone" for that purpose. | For the Provisioning purpose, step (d) only erases the private key after the grace period; the row stays Retiring (erased) until the next wizard run removes it from the client and marks it Retired. The overview shows it as "on the provisioning client until the next setup run". |
| G11 | **The health check is polled often** (`/ready`); it must not call Keycloak. | It reads the table only. The result of the last verify pass is stored on the Active key row (`LastVerifiedAt`, `TargetsBehind`), so every instance sees it. |
| G12 | **An enterprise realm deleted by hand** would make every verify pass fail and stall rotation forever. | A target whose realm does not exist is skipped with a Warning (the organization is broken anyway; GU-126 and the GU-69 sweep deal with realms). Only "realm exists, client missing or behind" blocks a step, and a Provisioning organization's client appears within its 10-minute window or the sweep removes the organization. |
| G13 | **A PAR failure after the sign-in flow state is written** leaves an unused state row. | Harmless: the AuthFlowState sweeper removes expired rows. If the state is written after the URL today, it stays that way. |
| G14 | **Changing settings that do not exist as providers** (`auth.client-keys.provider` = `aws-kms` without the package). | Already in Requirement 1.1: the rotation stops at (a) with a Warning and the health check degraded; the Active key keeps working. |
| G15 | **FIPS:** where the cryptography runs. | ES256 and PS256 use .NET's `ECDsa` and `RSA`, which call the operating system's library (OpenSSL on Linux, CNG on Windows): FIPS-validated when the host runs in FIPS mode (GU-144). Random values (`kid`, `jti`) come from `RandomNumberGenerator`. |
| G16 | **The secret settings after the upgrade** on a deployment that has them. | The auth seeder deletes the two definitions and their values (Requirement 1.6); Keycloak's clients keep an unused secret internally until the wizard switches them, after which Keycloak no longer accepts a secret for them (tested: a `client_secret` is refused). |
| G17 | **Integration tests without Keycloak** register no publisher, but the auth factory starts the hosted services. | G1's rule (no publisher, no sweep). The factory's tests that need keys get one created and activated by a test helper. |

Changes to the design from this table: `Thumbprint`, `LastVerifiedAt` and `TargetsBehind` columns (§3); `iat` 5 seconds in the past (§5); `ClientKeyPublishConcurrency` (§6.5); Provisioning step (d) (§6.3); the health check message for G2 (§8); `PrepareAsync` for an undecryptable key (§9).

**Changes found while building PR 4 (2026-12-19):**
- **Repair after setup.** Once setup is complete the bootstrap token is refused, so the setup step `keycloak-bootstrap` cannot run again: the way back of G2 and G3, and the only replacement of the provisioning key (D10), did not exist on a live deployment. Added (Rob, option A): `POST /api/system/client-keys/repair` (System Admin, checked in the service) with a Keycloak master admin's username and password for that request only, never stored or logged, and `replaceProvisioningKey` / `immediately`. It runs `KeycloakClientsConfigurator` (GroundUp.Services), which the wizard's step now uses too, then checks every client. Project Tracker: **Repair with Keycloak admin** on System › Sign-in keys. Every message that said "run keycloak-bootstrap again" now points to the repair.
- **Health: clients behind is Degraded, not Unhealthy** (Rob agreed). The table only shows that some clients were behind at the last check, which also happens briefly when Keycloak or one realm is unreachable, and a restart fixes neither. Unhealthy is kept for no Active key.
