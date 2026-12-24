import { generateKeyPairSync } from 'node:crypto';
import { expect, test, type Browser, type Page, type Response } from '@playwright/test';
import { openBrowser, signIn, type Person } from './support/app';
import { sam } from './support/users';

interface OverviewKey {
  kid: string;
  purpose: number;
  status: number;
  origin: number;
}

const KEYCLOAK_CLIENTS = 0;
const ACTIVE = 1;
const RETIRING = 2;
const RETIRED = 3;
const IMPORTED = 1;
const PROVISIONING = 1;
const PAGE = '/system/admin/sign-in-keys';
const KEYCLOAK_ADMIN = process.env.E2E_KEYCLOAK_ADMIN ?? 'admin';
const KEYCLOAK_ADMIN_PASSWORD = process.env.E2E_KEYCLOAK_ADMIN_PASSWORD ?? 'admin';

/**
 * TESTING.md Part 17: sign-in keys (GU-143). Sam, a System Admin, opens System › Sign-in keys and rotates the key the
 * API signs in to Keycloak with: the new key is Active and the old one Retiring; then with "Remove the old key at
 * once" the old key is Retired; a key in the wrong format is refused with the reason; an imported key becomes Active;
 * Rotate now goes back to a generated key; Repair with Keycloak admin gives the provisioning client a new key (after
 * setup, the only way to). After every change Sam signs in again in a fresh browser, which pushes the
 * sign-in to Keycloak (PAR) and exchanges the code with the current key. The specs that run after this one sign in
 * with the rotated keys too.
 */
test.describe.serial('Part 17: sign-in keys', () => {
  let sammy: Person;

  test.beforeAll(async ({ browser }) => {
    sammy = await openBrowser(browser, sam);
  });

  test.afterAll(async () => {
    await sammy?.context.close().catch(() => undefined);
  });

  test('17.1 Sam sees the keys, with one Active key for the Keycloak clients and one for the provisioning client', async () => {
    const { page } = sammy;
    await signIn(sammy);
    await page.goto('/system/admin/members');
    // Reached from the gear's System administration, then its menu
    await page.getByRole('banner').getByRole('button', { name: 'Settings', exact: true }).click();
    await page.getByRole('menu', { name: 'Settings', exact: true }).getByRole('menuitem', { name: 'System administration' }).click();
    await page.getByRole('navigation', { name: 'System administration' }).getByRole('link', { name: 'Sign-in keys' }).click();
    await expect(page).toHaveURL(new RegExp(`${PAGE}$`));
    await expect(page.getByRole('heading', { name: 'Sign-in keys' })).toBeVisible();
    const table = page.getByRole('table', { name: 'Sign-in keys' });
    await expect(table.getByRole('row').filter({ hasText: 'Keycloak clients' }).filter({ hasText: 'Active' })).toHaveCount(1);
    await expect(table.getByRole('row').filter({ hasText: 'Provisioning client' }).filter({ hasText: 'Active' })).toHaveCount(1);
  });

  test('17.2 Rotate now: a new key is Active, the old one Retiring, and signing in works', async ({ browser }) => {
    const { page } = sammy;
    const before = await activeKid(page);
    await page.getByRole('button', { name: 'Rotate now' }).click();
    const dialog = page.getByRole('dialog', { name: 'Rotate the sign-in key now?' });
    const keys = await keysFrom(page, '/rotate', () => dialog.getByRole('button', { name: 'Rotate now' }).click());

    const active = only(keys, ACTIVE);
    expect(active.kid).not.toBe(before);
    expect(keys.find((k) => k.kid === before)?.status).toBe(RETIRING);
    await expect(page.getByText(`Key ${active.kid} is Active.`)).toBeVisible();
    await expect(row(page, before)).toContainText('Retiring');
    await signsInAgain(browser);
  });

  test('17.3 With "Remove the old key at once" the old key is Retired straight away', async ({ browser }) => {
    const { page } = sammy;
    const before = await activeKid(page);
    await page.getByRole('button', { name: 'Rotate now' }).click();
    const dialog = page.getByRole('dialog', { name: 'Rotate the sign-in key now?' });
    await dialog.getByLabel('Remove the old key at once (the key was exposed)').check();
    await expect(dialog.getByText('stops working everywhere straight away')).toBeVisible();
    const keys = await keysFrom(page, '/rotate', () => dialog.getByRole('button', { name: 'Rotate and remove the old key' }).click());

    expect(keys.find((k) => k.kid === before)?.status).toBe(RETIRED);
    await expect(page.getByText(/and the old key was removed from every client/)).toBeVisible();
    await expect(row(page, before)).toContainText('Retired');
    await signsInAgain(browser);
  });

  test('17.4 A key in the wrong format is refused with the reason', async () => {
    const { page } = sammy;
    const sec1 = generateKeyPairSync('ec', { namedCurve: 'P-256' }).privateKey.export({ format: 'pem', type: 'sec1' }).toString();
    await page.getByRole('button', { name: 'Import a key' }).click();
    const dialog = page.getByRole('dialog', { name: 'Import a sign-in key' });
    await expect(dialog.getByText('An imported key is not rotated automatically.', { exact: false })).toBeVisible();
    await dialog.getByLabel('Private key (PEM)').fill(sec1);
    await dialog.getByRole('button', { name: 'Import', exact: true }).click();

    await expect(dialog.getByText('Could not import the key')).toBeVisible();
    await expect(dialog.getByText(/older EC PRIVATE KEY format/)).toBeVisible();
    await dialog.getByRole('button', { name: 'Cancel' }).click();
  });

  test('17.5 An imported key becomes Active, and signing in works with it', async ({ browser }) => {
    const { page } = sammy;
    const pkcs8 = generateKeyPairSync('ec', { namedCurve: 'P-256' }).privateKey.export({ format: 'pem', type: 'pkcs8' }).toString();
    await page.getByRole('button', { name: 'Import a key' }).click();
    const dialog = page.getByRole('dialog', { name: 'Import a sign-in key' });
    await dialog.getByLabel('Private key (PEM)').fill(pkcs8);
    const keys = await keysFrom(page, '/import', () => dialog.getByRole('button', { name: 'Import', exact: true }).click());

    const imported = only(keys, ACTIVE);
    expect(imported.origin).toBe(IMPORTED);
    await expect(page.getByText('The imported key is Active.')).toBeVisible();
    await expect(row(page, imported.kid)).toContainText('Imported: not rotated automatically.');
    await signsInAgain(browser);
  });

  test('17.6 Rotate now goes back to a generated key', async ({ browser }) => {
    const { page } = sammy;
    await page.getByRole('button', { name: 'Rotate now' }).click();
    const dialog = page.getByRole('dialog', { name: 'Rotate the sign-in key now?' });
    const keys = await keysFrom(page, '/rotate', () => dialog.getByRole('button', { name: 'Rotate now' }).click());

    expect(only(keys, ACTIVE).origin).not.toBe(IMPORTED);
    await signsInAgain(browser);
  });

  test('17.7 Repair with Keycloak admin gives the provisioning client a new key', async ({ browser }) => {
    const { page } = sammy;
    const provisioningRow = page.getByRole('table', { name: 'Sign-in keys' }).getByRole('row').filter({ hasText: 'Provisioning client' }).filter({ hasText: 'Active' });
    const before = await provisioningRow.getAttribute('data-kid');
    await page.getByRole('button', { name: 'Repair with Keycloak admin' }).click();
    const dialog = page.getByRole('dialog', { name: 'Repair with Keycloak admin' });
    await dialog.getByLabel('Keycloak admin username').fill(KEYCLOAK_ADMIN);
    await dialog.getByLabel('Keycloak admin password').fill(KEYCLOAK_ADMIN_PASSWORD);
    await dialog.getByLabel('Give the provisioning client a new key').check();
    await expect(dialog.getByText('stays on its client until the next repair')).toBeVisible();
    const keys = await keysFrom(page, '/repair', () => dialog.getByRole('button', { name: 'Repair', exact: true }).click());

    const provisioning = keys.filter((k) => k.purpose === PROVISIONING && k.status === ACTIVE);
    expect(provisioning).toHaveLength(1);
    expect(provisioning[0]!.kid).not.toBe(before);
    expect(keys.find((k) => k.kid === before)?.status).toBe(RETIRING);
    await expect(page.getByText('the provisioning client has a new key')).toBeVisible();
    await signsInAgain(browser);
  });

  /** The Keycloak clients' Active key on the page. */
  async function activeKid(page: Page): Promise<string> {
    const active = page
      .getByRole('table', { name: 'Sign-in keys' })
      .getByRole('row')
      .filter({ hasText: 'Keycloak clients' })
      .filter({ hasText: 'Active' });
    await expect(active).toHaveCount(1);
    return (await active.getAttribute('data-kid'))!;
  }

  function row(page: Page, kid: string) {
    return page.locator(`tr[data-kid="${kid}"]`);
  }

  /** Runs `act` and returns the keys from the response of POST {PAGE's API}{path}. */
  async function keysFrom(page: Page, path: string, act: () => Promise<void>): Promise<OverviewKey[]> {
    const response = page.waitForResponse(
      (r: Response) => r.request().method() === 'POST' && new URL(r.url()).pathname === `/api/system/client-keys${path}`,
    );
    await act();
    const answered = await response;
    expect(answered.status()).toBe(200);
    return ((await answered.json()) as { data: { keys: OverviewKey[] } }).data.keys;
  }

  function only(keys: OverviewKey[], status: number): OverviewKey {
    const found = keys.filter((k) => k.purpose === KEYCLOAK_CLIENTS && k.status === status);
    expect(found).toHaveLength(1);
    return found[0]!;
  }

  /** A fresh browser signs in: PAR and the code exchange both use the current key. */
  async function signsInAgain(browser: Browser): Promise<void> {
    const fresh = await openBrowser(browser, sam);
    try {
      await signIn(fresh);
    } finally {
      await fresh.context.close();
    }
  }
});
