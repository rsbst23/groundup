import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import type { Page } from '@playwright/test';

/**
 * The dev stack behind the recordings' off-camera work: Postgres through `docker exec`, Keycloak's admin API, and the
 * app's API as a signed-in person. Only what the API cannot do yet (removing an enterprise organization, GU-126) goes
 * to the database.
 */

const CONTAINER = process.env.E2E_POSTGRES_CONTAINER ?? 'project-tracker-postgres-1';
const DB_USER = process.env.E2E_POSTGRES_USER ?? 'project_tracker';
const DATABASE = process.env.E2E_POSTGRES_DB ?? 'project_tracker';
const KEYCLOAK = process.env.E2E_KEYCLOAK_URL ?? 'http://localhost:8080';
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

function psql(sql: string): string {
  return execFileSync('docker', ['exec', '-i', CONTAINER, 'psql', '-U', DB_USER, '-d', DATABASE, '-v', 'ON_ERROR_STOP=1', '-q', '-t', '-A'], {
    input: sql,
    encoding: 'utf8',
  });
}

async function adminToken(): Promise<string> {
  const response = await fetch(`${KEYCLOAK}/realms/master/protocol/openid-connect/token`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({
      grant_type: 'password',
      client_id: 'admin-cli',
      username: process.env.E2E_KEYCLOAK_ADMIN ?? 'admin',
      password: process.env.E2E_KEYCLOAK_ADMIN_PASSWORD ?? 'admin',
    }),
  });
  if (!response.ok) {
    throw new Error(`Keycloak admin login failed: ${response.status}`);
  }
  return ((await response.json()) as { access_token: string }).access_token;
}

/** An enterprise organization's realm (`org-{id without dashes}`, as the API names it). */
export const realmOf = (tenantId: string) => `org-${tenantId.replace(/-/g, '')}`;

/**
 * Removes the enterprise organizations with `slug` an earlier recording made: their realms, then the organizations
 * (soft-deleted, as the e2e tests do, with the slug renamed so the name and the address are free again).
 */
export async function removeEnterpriseOrganization(slug: string): Promise<void> {
  const ids = psql(`SELECT "Id" FROM "AuthTenants" WHERE "Slug" = '${slug.replace(/'/g, "''")}' AND "TenantType" = 1;`)
    .split(/\s+/)
    .filter((id) => GUID.test(id));
  const token = await adminToken();
  for (const id of ids) {
    await fetch(`${KEYCLOAK}/admin/realms/${realmOf(id)}`, { method: 'DELETE', headers: { Authorization: `Bearer ${token}` } });
    psql(`UPDATE "AuthTenants" SET "IsDeleted" = true, "DeletedAt" = now(), "DeletedBy" = 'demo', "IsActive" = false,
      "Slug" = "Slug" || '-removed-' || substr(md5("Id"::text), 1, 8) WHERE "Id" = '${id}';`);
  }
}

/** Marks an account of a realm as having verified its email (the recording cannot open the inbox). */
export async function confirmEmail(realm: string, email: string): Promise<void> {
  const token = await adminToken();
  const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };
  const found = await fetch(`${KEYCLOAK}/admin/realms/${realm}/users?exact=true&email=${encodeURIComponent(email)}`, { headers });
  const users = (await found.json()) as { id: string }[];
  if (users.length === 0) {
    throw new Error(`No account ${email} in ${realm}`);
  }
  const updated = await fetch(`${KEYCLOAK}/admin/realms/${realm}/users/${users[0]!.id}`, {
    method: 'PUT',
    headers,
    body: JSON.stringify({ emailVerified: true, requiredActions: [] }),
  });
  if (!updated.ok) {
    throw new Error(`Confirming ${email} failed: ${updated.status}`);
  }
}

/** Enables or disables an account of a realm (a company removing a leaver). */
export async function setAccountEnabled(realm: string, username: string, enabled: boolean): Promise<void> {
  const token = await adminToken();
  const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };
  const found = await fetch(`${KEYCLOAK}/admin/realms/${realm}/users?exact=true&username=${encodeURIComponent(username)}`, { headers });
  const users = (await found.json()) as { id: string }[];
  if (users[0]) {
    await fetch(`${KEYCLOAK}/admin/realms/${realm}/users/${users[0].id}`, { method: 'PUT', headers, body: JSON.stringify({ enabled }) });
  }
}

/** A value of `apps/ProjectTracker/.env`, or undefined. */
export function devEnv(key: string): string | undefined {
  const file = readFileSync(resolve(process.cwd(), '../.env'), 'utf8');
  const line = file.split(/\r?\n/).find((l) => l.startsWith(`${key}=`));
  return line?.slice(key.length + 1).trim();
}

/**
 * Sets a setting at System level through the API, as the signed-in System Admin of `page` (a secret one is encrypted
 * by the API, so it cannot go to the database directly).
 */
export async function setSystemSetting(page: Page, key: string, value: string): Promise<void> {
  const csrf = await page.request.get('/auth/csrf');
  const body = (await csrf.json()) as { token?: string; data?: { token?: string } | string };
  const token = body.token ?? (typeof body.data === 'string' ? body.data : body.data?.token);
  const chain = (await (await page.request.get(`/api/settings/${encodeURIComponent(key)}/values`)).json()) as {
    data: { chain: { levelKey: string; levelId: string; scopeId: string }[] };
  };
  const system = chain.data.chain.find((node) => node.levelKey === 'system');
  if (!system || !token) {
    throw new Error(`Cannot set ${key}: no System level or no CSRF token`);
  }
  const saved = await page.request.put(`/api/settings/${encodeURIComponent(key)}`, {
    headers: { 'X-CSRF-Token': token },
    data: { value, levelId: system.levelId, scopeId: system.scopeId },
  });
  if (!saved.ok()) {
    throw new Error(`Setting ${key} failed: ${saved.status()} ${await saved.text()}`);
  }
}
