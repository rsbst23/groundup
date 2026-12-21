import { expect, test } from '@playwright/test';
import { createPolicy, openArea, openBrowser, organizationPath, pickOption, signUpWithOrganization, type Person } from './support/app';
import { newUser, runId } from './support/users';

/**
 * TESTING.md Part 12: permission keys and the policy editor (GU-118, GU-110). Alice builds a policy by
 * access level, sees the editor warn about a missing permission, adds it and saves. Every run uses a
 * new person and names (the run's id).
 */
test.describe.serial('Part 12: permission keys and the policy editor', () => {
  const organization = `E2E Keys Org ${runId}`;
  const policyName = `Role editors ${runId}`;
  let alice: Person;

  test.beforeAll(async ({ browser }) => {
    alice = await openBrowser(browser, newUser('Alice'));
  });

  test.afterAll(async () => {
    await alice?.context.close().catch(() => undefined);
  });

  const summary = () => alice.page.getByRole('alert').filter({ hasText: 'allowed' });
  const warning = () => alice.page.getByRole('alert').filter({ hasText: 'not much use without' });

  test('12.1 A permission that needs another one shows a warning, and Add these fixes it', async () => {
    const { page } = alice;
    await signUpWithOrganization(alice, organization);
    await organizationPath(page, organization);
    await openArea(page, 'Policies');
    // auth.roles.update asks for auth.roles.read; the policy is saved all the same (advice only)
    await createPolicy(page, policyName, ['auth.roles.update']);
    await expect(warning()).toContainText('Read Roles');
    await expect(page.getByRole('row').filter({ hasText: 'auth.roles.update' }).getByText('Needs: Read Roles')).toBeVisible();
    await warning().getByRole('button', { name: /Add these/ }).click();
    await expect(warning()).toHaveCount(0);
    await expect(summary()).toContainText('unsaved changes: +1');
    await expect(summary()).toContainText('Read 1 · Write 1 · Permissions management 0');
    await page.getByRole('button', { name: 'Save', exact: true }).click();
    await expect(summary()).toContainText('2 allowed · 0 denied');
    await expect(summary()).not.toContainText('unsaved');
  });

  test('12.2 Read only, Read and write and Full access add a whole module by access level', async () => {
    const { page } = alice;
    const available = page.getByRole('heading', { name: 'Available' }).locator('..');
    await pickOption(page, available, 'Module', 'auth');
    await available.getByRole('button', { name: 'Read only' }).click();
    // The seven Read keys of auth (GU-69 part 2 added Read Sign-in Settings); the one Write key already in the policy stays
    await expect(summary()).toContainText('Read 7 · Write 1 · Permissions management 0');
    await available.getByRole('button', { name: 'Read and write' }).click();
    await expect(summary()).toContainText('Read 7 · Write 11 · Permissions management 0');
    await available.getByRole('button', { name: 'Full access' }).click();
    await expect(summary()).toContainText('Read 7 · Write 11 · Permissions management 8');
    // Nothing is saved until Save: Discard goes back to the saved policy
    await page.getByRole('button', { name: 'Discard' }).click();
    await expect(summary()).toContainText('2 allowed · 0 denied');
  });

  test('12.3 Add all N matching follows the filters', async () => {
    const { page } = alice;
    const available = page.getByRole('heading', { name: 'Available' }).locator('..');
    // createPolicy left its last search in the box
    await page.getByLabel('Search name, key or description').clear();
    await pickOption(page, available, 'Resource', 'roles');
    await pickOption(page, available, 'Access level', 'Write');
    // auth.roles.create, update and delete (update is in the policy already)
    await expect(available.getByRole('button', { name: 'Add all 3 matching ›' })).toBeVisible();
    await available.getByRole('button', { name: 'Add all 3 matching ›' }).click();
    await expect(summary()).toContainText('unsaved changes: +2');
    await expect(summary()).toContainText('Write 3');
    await page.getByRole('button', { name: 'Discard' }).click();
    await expect(summary()).toContainText('2 allowed · 0 denied');
  });
});
