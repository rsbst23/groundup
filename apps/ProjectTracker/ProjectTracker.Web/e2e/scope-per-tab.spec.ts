import { expect, test, type Page } from '@playwright/test';
import {
  createRole,
  createWorkspace,
  inviteAndAccept,
  openArea,
  openBrowser,
  scopePath,
  searchAndEnterScope,
  signIn,
  signUpWithOrganization,
  type Person,
} from './support/app';
import { newUser, runId, sam } from './support/users';

/**
 * TESTING.md Part 8: each tab in its own scope (GU-112). One sign-in, two tabs: Alice works in two
 * workspaces side by side, Sam in two organizations; a link to a workspace Bob is not in tells him
 * he cannot open it. Every run uses new people and names (the run's id).
 */
test.describe.serial('Part 8: each tab in its own scope', () => {
  const organization = `E2E Tabs Org ${runId}`;
  const bobsOrganization = `E2E Bob Org ${runId}`;
  const caseA = `Tab Case A ${runId}`;
  const caseB = `Tab Case B ${runId}`;
  let alice: Person;
  let bob: Person;
  let tabB: Page;
  let caseAPath: string;
  let caseBPath: string;

  test.beforeAll(async ({ browser }) => {
    alice = await openBrowser(browser, newUser('Alice'));
    bob = await openBrowser(browser, newUser('Bob'));
  });

  test.afterAll(async () => {
    // Closing can trip over Playwright's own trace files for these long-lived contexts (ENOENT);
    // the steps have finished by then, so that is not a failure of the part
    await alice?.context.close().catch(() => undefined);
    await bob?.context.close().catch(() => undefined);
  });

  test('8.1 Alice founds an organization with two workspaces; Bob joins it', async () => {
    const { page } = alice;
    await signUpWithOrganization(alice, organization);
    await openArea(page, 'Roles');
    await createRole(page, 'Member', `People in ${organization}`);
    await inviteAndAccept(alice, bob, 'Member');
    await expect(scopePath(bob.page)).toContainText(organization);

    await openArea(page, 'Home');
    caseAPath = await createWorkspace(page, organization, caseA);
    await searchAndEnterScope(page, organization);
    caseBPath = await createWorkspace(page, organization, caseB);
  });

  test('8.2 Two tabs, two workspaces: an action in one leaves the other', async () => {
    const tabA = alice.page;
    await tabA.goto(`${caseAPath}/members`);
    tabB = await alice.context.newPage();
    await tabB.goto(`${caseBPath}/members`);
    await expect(tabA.getByRole('heading', { name: `Members of ${caseA}` })).toBeVisible();
    await expect(tabB.getByRole('heading', { name: `Members of ${caseB}` })).toBeVisible();

    // Bob into Case A, in tab A
    await tabA.getByRole('button', { name: 'Add members' }).click();
    const dialog = tabA.getByRole('dialog', { name: `Add members to ${caseA}` });
    await dialog.getByRole('listitem').filter({ hasText: bob.user.email }).getByRole('button').click();
    await dialog.getByRole('button', { name: 'Add 1 person' }).click();
    await expect(dialog).toBeHidden();
    await expect(tabA.getByRole('row', { name: /Bob E2E/ })).toBeVisible();

    // Tab B is still in Case B, before and after a reload, and Bob is not a member there
    await tabB.reload();
    await expect(scopePath(tabB)).toContainText(caseB);
    await expect(tabB.getByRole('heading', { name: `Members of ${caseB}` })).toBeVisible();
    await expect(tabB.getByRole('row', { name: /Alice E2E/ })).toBeVisible();
    await expect(tabB.getByRole('row', { name: /Bob E2E/ })).toHaveCount(0);
    await tabA.reload();
    await expect(scopePath(tabA)).toContainText(caseA);
    await expect(tabA.getByRole('row', { name: /Bob E2E/ })).toBeVisible();
  });

  test('8.3 Make this my default: new tabs open there; open tabs stay', async () => {
    await openArea(tabB, 'Session');
    const defaultRow = tabB.getByRole('row', { name: /Default scope/ });
    await expect(tabB.getByRole('row', { name: /This tab's scope/ })).toContainText(caseB);
    await expect(defaultRow).toContainText(organization);
    await defaultRow.getByRole('button', { name: 'Make this my default' }).click();
    await expect(defaultRow).toContainText(caseB);
    await expect(defaultRow.getByRole('button', { name: 'Make this my default' })).toHaveCount(0);

    const fresh = await alice.context.newPage();
    await fresh.goto('/');
    await expect(fresh).toHaveURL(new RegExp(`${caseBPath}$`));
    await expect(scopePath(fresh)).toContainText(caseB);
    await fresh.close();

    await alice.page.reload();
    await expect(scopePath(alice.page)).toContainText(caseA);
  });

  test("8.4 Bob opens a link to a workspace he is not in: he can't open it", async () => {
    const { page } = bob;
    await page.goto(`${caseBPath}/members`);
    await expect(page.getByText("You can't open this")).toBeVisible();
    await page.getByRole('link', { name: 'Go to your default scope' }).click();
    await expect(scopePath(page)).toContainText(organization);

    // The workspace he is in opens
    await page.goto(`${caseAPath}/members`);
    await expect(scopePath(page)).toContainText(caseA);
  });

  test('8.5 Sam, System Admin, in two organizations in two tabs', async ({ browser }) => {
    // Bob founds his own organization, so there are two
    await openArea(bob.page, 'Session');
    await bob.page.getByLabel('Name', { exact: true }).fill(bobsOrganization);
    await bob.page.getByRole('button', { name: 'Create', exact: true }).click();
    await expect(bob.page.getByText(`Created ${bobsOrganization}`)).toBeVisible();

    const samPerson = await openBrowser(browser, sam);
    try {
      await signIn(samPerson);
      const tab1 = samPerson.page;
      const tab2 = await samPerson.context.newPage();
      await tab2.goto('/');
      await searchAndEnterScope(tab1, organization);
      await searchAndEnterScope(tab2, bobsOrganization);
      await openArea(tab1, 'Members');
      await openArea(tab2, 'Members');

      await expect(tab1.getByRole('heading', { name: `Members of ${organization}` })).toBeVisible();
      await expect(tab2.getByRole('heading', { name: `Members of ${bobsOrganization}` })).toBeVisible();
      await expect(tab1.getByRole('row', { name: /Alice E2E/ })).toBeVisible();
      await expect(tab2.getByRole('row', { name: /Bob E2E/ })).toBeVisible();
      await expect(tab2.getByRole('row', { name: /Alice E2E/ })).toHaveCount(0);

      // Each tab keeps its organization after the other moved
      await tab1.reload();
      await expect(scopePath(tab1)).toContainText(organization);
      await expect(scopePath(tab1)).not.toContainText(bobsOrganization);
    } finally {
      await samPerson.context.close();
    }
  });
});
