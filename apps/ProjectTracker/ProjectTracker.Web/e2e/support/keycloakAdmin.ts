import type { TestUser } from './users';

/**
 * Creates test accounts through Keycloak's admin API, with the email already verified, so the tests
 * never make Keycloak send an email (the dev .env may point Keycloak at a real SMTP server). The
 * master login is the dev stack's (docker-compose.keycloak.yml; scripts/dev-setup.ps1 uses the same).
 */
const KEYCLOAK = process.env.E2E_KEYCLOAK_URL ?? 'http://localhost:8080';
const REALM = process.env.E2E_KEYCLOAK_REALM ?? 'project-tracker';
const ADMIN_USER = process.env.E2E_KEYCLOAK_ADMIN ?? 'admin';
const ADMIN_PASSWORD = process.env.E2E_KEYCLOAK_ADMIN_PASSWORD ?? 'admin';

async function adminToken(): Promise<string> {
  const response = await fetch(`${KEYCLOAK}/realms/master/protocol/openid-connect/token`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({ grant_type: 'password', client_id: 'admin-cli', username: ADMIN_USER, password: ADMIN_PASSWORD }),
  });
  if (!response.ok) {
    throw new Error(`Keycloak admin login failed: ${response.status}`);
  }
  return ((await response.json()) as { access_token: string }).access_token;
}

/**
 * Creates the account (verified, with its password), or leaves an existing one as it is. In the shared realm, or in
 * `realm` (an enterprise organization's, GU-69 part 2).
 */
export async function ensureKeycloakUser(user: TestUser, realm: string = REALM): Promise<void> {
  const token = await adminToken();
  const response = await fetch(`${KEYCLOAK}/admin/realms/${encodeURIComponent(realm)}/users`, {
    method: 'POST',
    headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
    body: JSON.stringify({
      username: user.email,
      email: user.email,
      firstName: user.first,
      lastName: user.last,
      enabled: true,
      emailVerified: true,
      requiredActions: [],
      credentials: [{ type: 'password', value: user.password, temporary: false }],
    }),
  });
  if (!response.ok && response.status !== 409) {
    throw new Error(`Creating ${user.email} in Keycloak failed: ${response.status} ${await response.text()}`);
  }
}

/** The dev-only realm that plays a company's sign-in system (keycloak/corp-idp.json, GU-69 part 3). */
export const CORP_IDP = 'corp-idp';

/** The alias the tests give `corp-idp` in an organization's realm, and enter on Organization › Sign-in. */
export const CORP_ALIAS = 'corp';

/**
 * Connects `corp-idp` to an organization's realm as its company sign-in, as the enterprise admin guide tells an admin
 * to in the realm's console: OpenID Connect, the broker client and its dev secret posted, Trust email on, accounts
 * imported. Keycloak signs into `corp-idp` server to server on localhost:8080, which is itself inside the container.
 */
export async function connectCorpIdp(realm: string): Promise<void> {
  const token = await adminToken();
  const issuer = `${KEYCLOAK}/realms/${CORP_IDP}`;
  const response = await fetch(`${KEYCLOAK}/admin/realms/${encodeURIComponent(realm)}/identity-provider/instances`, {
    method: 'POST',
    headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
    body: JSON.stringify({
      alias: CORP_ALIAS,
      displayName: 'Corp',
      providerId: 'oidc',
      enabled: true,
      trustEmail: true,
      firstBrokerLoginFlowAlias: 'first broker login',
      config: {
        issuer,
        authorizationUrl: `${issuer}/protocol/openid-connect/auth`,
        tokenUrl: `${issuer}/protocol/openid-connect/token`,
        userInfoUrl: `${issuer}/protocol/openid-connect/userinfo`,
        jwksUrl: `${issuer}/protocol/openid-connect/certs`,
        logoutUrl: `${issuer}/protocol/openid-connect/logout`,
        useJwksUrl: 'true',
        validateSignature: 'true',
        clientId: 'groundup-broker',
        clientSecret: 'corp-idp-dev-secret',
        clientAuthMethod: 'client_secret_post',
        defaultScope: 'openid email profile',
        syncMode: 'IMPORT',
      },
    }),
  });
  if (!response.ok && response.status !== 409) {
    throw new Error(`Connecting ${CORP_IDP} to ${realm} failed: ${response.status} ${await response.text()}`);
  }
}

async function findUserId(token: string, realm: string, email: string): Promise<string | null> {
  const response = await fetch(
    `${KEYCLOAK}/admin/realms/${encodeURIComponent(realm)}/users?email=${encodeURIComponent(email)}&exact=true`,
    { headers: { Authorization: `Bearer ${token}` } },
  );
  if (!response.ok) {
    throw new Error(`Finding ${email} in ${realm} failed: ${response.status}`);
  }
  const users = (await response.json()) as { id: string }[];
  return users[0]?.id ?? null;
}

/** Enables or disables an account (a leaver: the company removes them from its sign-in system). */
export async function setKeycloakUserEnabled(email: string, enabled: boolean, realm: string): Promise<void> {
  const token = await adminToken();
  const id = await findUserId(token, realm, email);
  if (!id) {
    throw new Error(`${email} is not in ${realm}`);
  }
  const response = await fetch(`${KEYCLOAK}/admin/realms/${encodeURIComponent(realm)}/users/${id}`, {
    method: 'PUT',
    headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
    body: JSON.stringify({ enabled }),
  });
  if (!response.ok) {
    throw new Error(`Changing ${email} in ${realm} failed: ${response.status}`);
  }
}

/**
 * Deletes an account a test made in `corp-idp`, so the realm does not grow with every run; one that is already gone is
 * fine. Only this run's e2e accounts there: never the fixed employees of corp-idp.json, nor another realm's accounts.
 */
export async function deleteCorpIdpUser(email: string): Promise<void> {
  if (!/^e2e-[a-z0-9-]+@example\.com$/.test(email)) {
    throw new Error(`Refusing to delete ${email} from ${CORP_IDP}: not an e2e account`);
  }
  const token = await adminToken();
  const id = await findUserId(token, CORP_IDP, email);
  if (!id) {
    return;
  }
  const response = await fetch(`${KEYCLOAK}/admin/realms/${CORP_IDP}/users/${id}`, {
    method: 'DELETE',
    headers: { Authorization: `Bearer ${token}` },
  });
  if (!response.ok && response.status !== 404) {
    throw new Error(`Deleting ${email} from ${CORP_IDP} failed: ${response.status}`);
  }
}

/** A realm as Keycloak's admin API returns it (the fields the tests read), or null when it does not exist. */
export interface KeycloakRealm {
  realm: string;
  enabled: boolean;
  displayName?: string;
  passwordPolicy?: string;
  ssoSessionIdleTimeout?: number;
  registrationAllowed?: boolean;
}

export async function getRealm(name: string): Promise<KeycloakRealm | null> {
  const token = await adminToken();
  const response = await fetch(`${KEYCLOAK}/admin/realms/${encodeURIComponent(name)}`, { headers: { Authorization: `Bearer ${token}` } });
  if (response.status === 404) {
    return null;
  }
  if (!response.ok) {
    throw new Error(`Reading realm ${name} failed: ${response.status}`);
  }
  return (await response.json()) as KeycloakRealm;
}

/** Deletes a realm a test created (an enterprise organization's); one that is already gone is fine. */
export async function deleteRealm(name: string): Promise<void> {
  // Only an enterprise organization's realm: never the shared realm or master
  if (!/^org-[0-9a-f]{32}$/.test(name)) {
    throw new Error(`Refusing to delete realm ${name}: not an enterprise organization's realm`);
  }
  const token = await adminToken();
  const response = await fetch(`${KEYCLOAK}/admin/realms/${name}`, { method: 'DELETE', headers: { Authorization: `Bearer ${token}` } });
  if (!response.ok && response.status !== 404) {
    throw new Error(`Deleting realm ${name} failed: ${response.status}`);
  }
}
