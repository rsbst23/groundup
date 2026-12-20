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
