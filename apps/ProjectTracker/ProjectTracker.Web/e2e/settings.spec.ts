import { expect, test, type Locator, type Page } from '@playwright/test';
import {
  createRole,
  createWorkspace,
  escape,
  inviteAndAccept,
  openArea,
  openBrowser,
  pickOption,
  searchAndEnterScope,
  signIn,
  signUpWithOrganization,
  type Person,
} from './support/app';
import { newUser, runId, sam } from './support/users';

/**
 * TESTING.md Part 9: settings (GU-91). Alice sets a value at her organization and overrides it in a
 * workspace; two tabs show each scope's value; Bob, who may read settings below but not change them,
 * sees the values without Set; Sam sets a value at System that the organization inherits. Every run
 * uses new people and names (the run's id).
 */
test.describe.serial('Part 9: settings', () => {
  const organization = `E2E Settings Org ${runId}`;
  const workspace = `Settings Case ${runId}`;
  // demo.text takes letters and spaces only: the run's id, spelled with letters
  const systemText = `Run ${runId.replace(/\d/g, (d) => 'abcdefghij'[Number(d)]!)}`;
  let alice: Person;
  let bob: Person;
  let orgPath: string;
  let workspacePath: string;

  test.beforeAll(async ({ browser }) => {
    alice = await openBrowser(browser, newUser('Alice'));
    bob = await openBrowser(browser, newUser('Bob'));
  });

  test.afterAll(async () => {
    await alice?.context.close().catch(() => undefined);
    await bob?.context.close().catch(() => undefined);
  });

  test('9.1 Alice sets Count at her organization', async () => {
    const { page } = alice;
    await signUpWithOrganization(alice, organization);
    workspacePath = await createWorkspace(page, organization, workspace);
    await searchAndEnterScope(page, organization);
    await openArea(page, 'Settings');
    orgPath = new URL(page.url()).pathname.replace(/\/settings$/, '');
    await page.getByLabel('Search name or key').fill('demo.count');
    await expect(page.getByText('1–1 of 1')).toBeVisible();
    await page.getByRole('link', { name: 'Count', exact: true }).click();
    await expect(page.getByRole('heading', { name: 'Count' })).toBeVisible();

    const here = scopeRow(page, organization, 'tenant');
    await here.getByLabel('Count').fill('25');
    await here.getByRole('button', { name: 'Save' }).click();
    await expect(here.getByRole('button', { name: 'Clear' })).toBeVisible();
    await expect(scopeRow(page, workspace, 'workspace')).toContainText(new RegExp(`Inherits\\s*25\\s*from ${escape(organization)}`));

    // Out of range: the server refuses, and the value stays
    await here.getByLabel('Count').fill('500');
    await here.getByRole('button', { name: 'Save' }).click();
    await expect(here.getByRole('alert')).toContainText('Could not save Count');
    await expect(here.getByRole('alert')).toContainText('VALIDATION_FAILED');
    await page.reload();
    await expect(scopeRow(page, organization, 'tenant').getByLabel('Count')).toHaveValue('25');
  });

  test('9.2 Alice overrides it in the workspace, from the organization page', async () => {
    const { page } = alice;
    const row = scopeRow(page, workspace, 'workspace');
    await expect(row).toContainText(`from ${organization}`);
    await row.getByRole('button', { name: 'Set' }).click();
    await row.getByLabel('Count').fill('40');
    await row.getByRole('button', { name: 'Save' }).click();
    await expect(row).toContainText('40');
    await expect(row).toContainText('set here');

    await page.getByLabel('Only show overrides').check();
    await expect(page).toHaveURL(/overrides=true/);
    await expect(row).toBeVisible();
    await page.reload();
    await expect(page.getByLabel('Only show overrides')).toBeChecked();
    await expect(scopeRow(page, workspace, 'workspace')).toContainText('set here');
  });

  test('9.3 Two tabs show each scope\u2019s value', async () => {
    const orgTab = alice.page;
    const workspaceTab = await alice.context.newPage();
    await workspaceTab.goto(`${workspacePath}/settings/demo.count`);
    await expect(scopeRow(workspaceTab, workspace, 'workspace').getByLabel('Count')).toHaveValue('40');
    const above = scopeRow(workspaceTab, organization, 'tenant');
    await expect(above).toContainText('25');
    await expect(above.getByRole('link', { name: `Open ${organization}` })).toBeVisible();

    await orgTab.reload();
    await expect(scopeRow(orgTab, organization, 'tenant').getByLabel('Count')).toHaveValue('25');

    // Clearing the workspace's value: it inherits the organization's again
    await scopeRow(workspaceTab, workspace, 'workspace').getByRole('button', { name: 'Clear' }).click();
    await expect(scopeRow(workspaceTab, workspace, 'workspace')).toContainText(`from ${organization}`);
    await scopeRow(workspaceTab, workspace, 'workspace').getByLabel('Count').fill('40');
    await scopeRow(workspaceTab, workspace, 'workspace').getByRole('button', { name: 'Save' }).click();
    await expect(scopeRow(workspaceTab, workspace, 'workspace').getByRole('button', { name: 'Clear' })).toBeVisible();
    await workspaceTab.close();
  });

  test('9.4 Bob may read the settings below but not change them', async () => {
    const { page } = alice;
    await openArea(page, 'Policies');
    await createPolicy(page, 'Settings reader', ['settings.read', 'settings.read-below']);
    await openArea(page, 'Roles');
    await createRole(page, 'Settings viewer', `People in ${organization}`);
    await page.getByRole('button', { name: 'Attach policy' }).click();
    const dialog = page.getByRole('dialog', { name: 'Attach a policy to Settings viewer' });
    await pickOption(page, dialog, 'Policy', 'Settings reader (2 allowed · 0 denied)');
    await dialog.getByRole('button', { name: 'Attach' }).click();
    await expect(dialog).toBeHidden();
    await inviteAndAccept(alice, bob, 'Settings viewer');

    const bobs = bob.page;
    await bobs.goto(`${orgPath}/settings/demo.count`);
    const here = scopeRow(bobs, organization, 'tenant');
    await expect(here).toContainText('25');
    await expect(here).toContainText('you cannot change it here');
    await expect(here.getByLabel('Count')).toHaveCount(0);
    const below = scopeRow(bobs, workspace, 'workspace');
    await expect(below).toContainText('40');
    await expect(below).toContainText('you cannot change it here');
    await expect(below.getByRole('button', { name: 'Set' })).toHaveCount(0);
    await expect(below.getByRole('button', { name: 'Change' })).toHaveCount(0);
  });

  test('9.5 Sam sets Text at System; the organization inherits it', async ({ browser }) => {
    const admin = await openBrowser(browser, sam);
    try {
      await signIn(admin);
      const { page } = admin;
      await openArea(page, 'Settings');
      await page.goto(`${new URL(page.url()).pathname}/demo.text`);
      const system = scopeRow(page, 'System', 'system');
      await system.getByLabel('Text').fill(systemText);
      await system.getByRole('button', { name: 'Save' }).click();
      await expect(system.getByRole('button', { name: 'Clear' })).toBeVisible();

      await alice.page.goto(`${orgPath}/settings/demo.text`);
      await expect(scopeRow(alice.page, organization, 'tenant')).toContainText(systemText);
      await expect(scopeRow(alice.page, organization, 'tenant')).toContainText('from System');

      // The demo setting is shared by every run: put it back
      await system.getByRole('button', { name: 'Clear' }).click();
      await expect(system).toContainText('from the default');
    } finally {
      await admin.context.close().catch(() => undefined);
    }
  });
  test('9.6 Sam defines a setting; Alice sees it but not the admin page; Sam deletes it', async ({ browser }) => {
    const groupName = `E2E Group ${runId}`;
    const key = `e2e.color-${runId}`;
    const name = `E2E Color ${runId}`;
    const admin = await openBrowser(browser, sam);
    try {
      await signIn(admin);
      const { page } = admin;
      await openArea(page, 'Settings admin');

      await page.getByRole('tab', { name: 'Groups' }).click();
      await page.getByRole('button', { name: 'New group' }).click();
      let dialog = page.getByRole('dialog', { name: 'New group' });
      await dialog.getByRole('textbox', { name: /^Key/ }).fill(`e2e-${runId}`);
      await dialog.getByRole('textbox', { name: /^Name/ }).fill(groupName);
      await dialog.getByRole('button', { name: 'Create' }).click();
      await expect(dialog).toBeHidden();
      await expect(page.getByRole('row').filter({ hasText: groupName })).toBeVisible();

      await page.getByRole('tab', { name: 'Definitions' }).click();
      await page.getByRole('button', { name: 'New setting' }).click();
      dialog = page.getByRole('dialog', { name: 'New setting' });
      await dialog.getByRole('textbox', { name: /^Key/ }).fill(key);
      await dialog.getByRole('textbox', { name: /^Name/ }).fill(name);
      await pickOption(page, dialog, 'Group', groupName);
      for (const [index, value] of ['red', 'blue'].entries()) {
        await dialog.getByRole('button', { name: 'Add option' }).click();
        await dialog.getByRole('group', { name: `Option ${index + 1}` }).getByLabel('Value').fill(value);
      }
      await dialog.getByRole('button', { name: 'Create' }).click();
      await expect(dialog).toBeHidden();
      await page.getByLabel('Search name or key').fill(key);
      await expect(page.getByRole('row').filter({ hasText: key })).toContainText(groupName);

      // The same key again: refused (400), with the API's message in the dialog
      await page.getByRole('button', { name: 'New setting' }).click();
      await dialog.getByRole('textbox', { name: /^Key/ }).fill(key);
      await dialog.getByRole('textbox', { name: /^Name/ }).fill('Again');
      await dialog.getByRole('button', { name: 'Create' }).click();
      await expect(dialog.getByRole('alert')).toContainText('already exists');
      await dialog.getByRole('button', { name: 'Cancel' }).click();

      // Alice sees the new setting with its default (none), and her organization can set it
      await alice.page.goto(`${orgPath}/settings`);
      await alice.page.getByLabel('Search name or key').fill(key);
      await expect(alice.page.getByRole('link', { name, exact: true })).toBeVisible();
      await alice.page.goto(`${orgPath}/settings/admin`);
      await expect(alice.page.getByText('System Admin required')).toBeVisible();
      await expect(alice.page.getByRole('navigation').getByRole('link', { name: 'Settings admin' })).toHaveCount(0);

      // Sam deletes the setting, then the group
      await page.getByRole('row').filter({ hasText: key }).getByRole('button', { name: 'Delete' }).click();
      await page.getByRole('dialog', { name: 'Delete setting' }).getByRole('button', { name: 'Delete' }).click();
      await expect(page.getByRole('row').filter({ hasText: key })).toHaveCount(0);
      await page.getByRole('tab', { name: 'Groups' }).click();
      await page.getByRole('row').filter({ hasText: groupName }).getByRole('button', { name: 'Delete' }).click();
      await page.getByRole('dialog', { name: 'Delete group' }).getByRole('button', { name: 'Delete' }).click();
      await expect(page.getByRole('row').filter({ hasText: groupName })).toHaveCount(0);
    } finally {
      await admin.context.close().catch(() => undefined);
    }
  });
});

/** A scope's row on a setting's page, by its name and level. */
function scopeRow(page: Page, name: string, levelKey: string): Locator {
  return page.getByRole('group', { name: `${name} (${levelKey})`, exact: true });
}

/** Creates a policy on the Policies page with the given permissions, allowed, and saves it. */
async function createPolicy(page: Page, name: string, keys: string[]): Promise<void> {
  await page.getByRole('button', { name: 'New policy' }).click();
  const dialog = page.getByRole('dialog', { name: 'New policy' });
  await dialog.getByLabel('Name').fill(name);
  await dialog.getByRole('button', { name: 'Create and choose permissions' }).click();
  await expect(page.getByRole('heading', { name, exact: true })).toBeVisible();
  for (const key of keys) {
    await page.getByLabel('Search name, key or description').fill(key);
    const row = page.getByRole('row').filter({ has: page.getByRole('cell', { name: key, exact: true }) });
    await row.getByRole('button', { name: 'Add ›' }).click();
    // The permission is on both sides now; the left side says it is in the policy
    await expect(row.filter({ hasText: 'In policy' })).toHaveCount(1);
  }
  await page.getByRole('button', { name: 'Save', exact: true }).click();
  const bar = page.getByRole('alert').filter({ hasText: 'allowed' });
  await expect(bar).toContainText(`${keys.length} allowed · 0 denied`);
  await expect(bar).not.toContainText('unsaved');
}
