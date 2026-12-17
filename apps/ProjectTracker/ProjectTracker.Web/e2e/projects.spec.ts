import { expect, test, type Locator } from '@playwright/test';
import {
  createRole,
  inviteAndAccept,
  openArea,
  openBrowser,
  organizationPath,
  scopePath,
  signUpWithOrganization,
  type Person,
} from './support/app';
import { newUser, runId } from './support/users';

/**
 * TESTING.md Part 13: projects (GU-113), steps 13.1 to 13.3. Dana founds an organization and creates its
 * first project from the first screen, then another from the sidebar; the Projects page lists them and
 * the dialog refuses a taken name or key. Erin, a member without the permission, cannot create one.
 * Every run uses new people and names (the run's id).
 */
test.describe.serial('Part 13: projects', () => {
  const organization = `E2E Projects ${runId}`;
  const first = `Web Store ${runId}`;
  const second = `Mobile App ${runId}`;
  let dana: Person;
  let erin: Person;
  let orgPath: string;

  test.beforeAll(async ({ browser }) => {
    dana = await openBrowser(browser, newUser('Dana'));
    erin = await openBrowser(browser, newUser('Erin'));
  });

  test.afterAll(async () => {
    await dana?.context.close().catch(() => undefined);
    await erin?.context.close().catch(() => undefined);
  });

  const sidebar = (person: Person): Locator => person.page.getByRole('navigation', { name: 'Work' });

  /** The sidebar's project links, in order (the ones of this run). */
  async function sidebarProjects(person: Person): Promise<string[]> {
    const texts = await sidebar(person).getByRole('link').allTextContents();
    return texts.map((t) => [first, second].find((name) => t.startsWith(name))).filter((n): n is string => n !== undefined);
  }

  test('13.1 Dana creates the organization’s first project from the first screen', async () => {
    const { page } = dana;
    await signUpWithOrganization(dana, organization);
    orgPath = await organizationPath(page, organization);
    await page.goto(`${orgPath}/for-you`);
    await expect(page.getByRole('heading', { name: 'Create your first project' })).toBeVisible();

    await page.getByRole('main').getByRole('button', { name: 'Create your first project' }).click();
    const dialog = page.getByRole('dialog', { name: 'Create project' });
    await expect(dialog.getByLabel('Access')).toHaveValue('Private');
    await dialog.getByLabel('Project name').fill(first);
    await expect(dialog.getByLabel('Key', { exact: true })).not.toHaveValue('');
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();

    await expect(page).toHaveURL(/\/projects\/[A-Z][A-Z0-9]{1,9}\/issues$/);
    await expect(scopePath(page)).toContainText(first);
    await page.goto(`${orgPath}/for-you`);
    await expect(page.getByRole('heading', { name: 'Create your first project' })).toHaveCount(0);
  });

  test('13.2 Dana creates another from the sidebar; the Projects page lists both; a taken name or key is refused', async () => {
    const { page } = dana;
    await sidebar(dana).getByRole('button', { name: 'Create project' }).click();
    let dialog = page.getByRole('dialog', { name: 'Create project' });
    await dialog.getByLabel('Project name').fill(second);
    await expect(dialog.getByLabel('Key', { exact: true })).not.toHaveValue('');
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();
    await expect(page).toHaveURL(/\/projects\/[A-Z][A-Z0-9]{1,9}\/issues$/);
    await expect(scopePath(page)).toContainText(second);

    // The sidebar shows the projects opened last, newest first
    await expect.poll(() => sidebarProjects(dana)).toEqual([second, first]);

    await page.goto(`${orgPath}/projects`);
    const list = page.getByRole('list', { name: 'Projects' });
    await expect(list.getByRole('link', { name: new RegExp(`^${first}`) })).toContainText('Private');
    await expect(list.getByRole('link', { name: new RegExp(`^${second}`) })).toContainText('Private');

    const taken = await keyOf(list, first);

    // A name taken, in any case
    await page.getByRole('main').getByRole('button', { name: 'Create project' }).click();
    dialog = page.getByRole('dialog', { name: 'Create project' });
    await dialog.getByLabel('Project name').fill(first.toLowerCase());
    await expect(dialog.getByLabel('Key', { exact: true })).not.toHaveValue('');
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();
    await expect(dialog.getByText(/is named/).first()).toBeVisible();

    // A key taken
    await dialog.getByLabel('Project name').fill(`Another ${runId}`);
    await dialog.getByLabel('Key', { exact: true }).fill(taken);
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();
    await expect(dialog.getByText(/has the key/).first()).toBeVisible();
    await dialog.getByRole('button', { name: 'Cancel' }).click();
    await expect(dialog).toBeHidden();
  });

  test('13.3 Erin, a member without the permission, cannot create a project', async () => {
    const { page } = dana;
    await openArea(page, 'Roles');
    await createRole(page, 'Member', `People in ${organization}`);
    await inviteAndAccept(dana, erin, 'Member');

    await erin.page.goto(`${orgPath}/for-you`);
    // Projects are private: Erin has no role in either of them
    await expect(erin.page.getByRole('heading', { name: 'No projects yet' })).toBeVisible();
    await expect(erin.page.getByRole('main').getByRole('button', { name: /Create (your first )?project/ })).toHaveCount(0);
    await expect(sidebar(erin).getByRole('button', { name: 'Create project' })).toBeDisabled();
    await erin.page.goto(`${orgPath}/projects`);
    await expect(erin.page.getByRole('main').getByRole('button', { name: 'Create project' })).toBeDisabled();
    await expect(erin.page.getByRole('main').getByText('No projects yet.')).toBeVisible();
  });
});

/** The key shown under a project's name in the Projects page: `WEB · Private`. */
async function keyOf(list: Locator, name: string): Promise<string> {
  const text = await list.getByRole('link', { name: new RegExp(`^${name}`) }).innerText();
  const match = /\b([A-Z][A-Z0-9]{1,9}) ·/.exec(text);
  if (!match) {
    throw new Error(`No key found in "${text}"`);
  }
  return match[1]!;
}
