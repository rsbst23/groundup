import { expect, test, type Page } from '@playwright/test';
import { createRole, openArea, openBrowser, organizationPath, sendInvitations, signUpWithOrganization, type Person } from './support/app';
import { newUser, runId } from './support/users';

/**
 * TESTING.md 5.11 (GU-92B): the administration lists filter by column like the issue list. Alice founds an
 * organization and invites two people, who are Pending members until they accept. The Invitations list's Status
 * column takes several values; the Members list filters its Status, and its Email through the user it belongs to
 * (a nested field in the API).
 */
test.describe.serial('Part 5.11: the administration lists filter by column', () => {
  const organization = `E2E Lists ${runId}`;
  const first = `e2e-first-${runId}@example.com`;
  const second = `e2e-second-${runId}@example.com`;
  let alice: Person;

  test.beforeAll(async ({ browser }) => {
    alice = await openBrowser(browser, newUser('Alice'));
  });
  test.afterAll(async () => {
    await alice?.context.close().catch(() => undefined);
  });

  /** The first cell of each row: an email on Invitations, a name on Members. */
  const firstCells = async (page: Page) =>
    (await page.getByRole('main').getByRole('row').allInnerTexts()).slice(1).map((row) => row.split('\t')[0]!.trim());
  // The open panel hides the rest of the page from getByRole, so each check closes it first
  const tick = async (page: Page, column: string, option: string) => {
    await page.getByRole('main').getByRole('button', { name: `Filter ${column}` }).click();
    const panel = page.getByRole('dialog', { name: `Filter ${column}` });
    await panel.getByLabel(option, { exact: true }).click();
    await expect(panel.getByLabel(option, { exact: true })).toBeChecked();
    await page.keyboard.press('Escape');
  };

  test('5.11 The Invitations list: Status, several at once', async () => {
    const { page } = alice;
    await signUpWithOrganization(alice, organization);
    const orgPath = await organizationPath(page, organization);
    await openArea(page, 'Roles');
    await createRole(page, 'Member', `People in ${organization}`);
    await page.goto(`${orgPath}/admin/invitations`);
    await sendInvitations(page, [first, second], 'Member');

    await tick(page, 'Status', 'Revoked');
    await expect(page.getByRole('main').getByText('Nothing matches.')).toBeVisible();
    await expect(page).toHaveURL(/status=2/);
    await tick(page, 'Status', 'Pending');
    await expect.poll(() => firstCells(page).then((cells) => cells.sort())).toEqual([first, second].sort());
    await expect(page.getByRole('main').getByText('Status: Pending, Revoked')).toBeVisible();
    // An old link with one status still opens filtered
    await page.goto(`${orgPath}/admin/invitations?status=2`);
    await expect(page.getByRole('main').getByText('Status: Revoked')).toBeVisible();
  });

  test('5.11 The Members list: Status, and Email through the member\'s user', async () => {
    const { page } = alice;
    const orgPath = await organizationPath(page, organization);
    await page.goto(`${orgPath}/admin/members`);
    await tick(page, 'Status', 'Pending');
    await expect.poll(async () => (await firstCells(page)).length).toBe(2);

    const main = page.getByRole('main');
    await main.getByRole('button', { name: 'Filter Email' }).click();
    await page.getByRole('dialog', { name: 'Filter Email' }).getByLabel('Contains').fill(`first-${runId}`);
    await expect(page).toHaveURL(/email=/);
    await page.keyboard.press('Escape');
    await expect.poll(async () => (await firstCells(page)).length).toBe(1);
    await expect(main.getByRole('row').nth(1)).toContainText(first);
    await expect(main.getByText(`Email: "first-${runId}"`, { exact: true })).toBeVisible();

    await main.getByRole('button', { name: 'Clear filters' }).click();
    await expect(main.getByRole('row').filter({ hasText: alice.user.email })).toBeVisible();
  });
});
