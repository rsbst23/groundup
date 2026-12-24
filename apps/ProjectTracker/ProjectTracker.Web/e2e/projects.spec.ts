import { expect, test, type Locator } from '@playwright/test';
import {
  createRole,
  inviteAndAccept,
  openArea,
  openBrowser,
  organizationPath,
  pickOption,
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
  let limitedPath: string;
  const renamed = `Renamed Shop ${runId}`;
  // A key of the letters Z and the run's digits: 2 to 10 characters, a letter first
  const newKey = `Z${runId.slice(-8)}`;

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
    await expect(dialog.getByLabel('Access')).toHaveText('Private');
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
    // The refusal belongs to the name that was refused: changing the name clears it
    await expect(dialog.getByText(/is named/)).toHaveCount(0);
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
    // The sidebar's + is only for those who may create projects (GU-165, as Jira's)
    await expect(sidebar(erin).getByRole('button', { name: 'Create project' })).toHaveCount(0);
    await erin.page.goto(`${orgPath}/projects`);
    await expect(erin.page.getByRole('main').getByRole('button', { name: 'Create project' })).toBeDisabled();
    await expect(erin.page.getByRole('main').getByText('No projects yet.')).toBeVisible();
  });

  test('13.4 A Limited project is open to the organization’s members to read, not to change', async () => {
    const limited = `Limited ${runId}`;
    const { page } = dana;
    await page.goto(`${orgPath}/projects`);
    await page.getByRole('main').getByRole('button', { name: 'Create project' }).click();
    const dialog = page.getByRole('dialog', { name: 'Create project' });
    await dialog.getByLabel('Project name').fill(limited);
    await expect(dialog.getByLabel('Key', { exact: true })).not.toHaveValue('');
    await pickOption(page, dialog, 'Access', 'Limited');
    await expect(dialog.getByText(/Every member of the organization can open the project and read it/)).toBeVisible();
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();
    await expect(page).toHaveURL(/\/projects\/[A-Z][A-Z0-9]{1,9}\/issues$/);
    const projectPath = new URL(page.url()).pathname.replace(/\/issues$/, '');
    limitedPath = projectPath;

    // Erin has no role in it and is not listed as a member, yet she finds it and opens it
    await erin.page.goto(`${orgPath}/projects`);
    const projects = erin.page.getByRole('list', { name: 'Projects' });
    const link = projects.getByRole('link', { name: new RegExp(`^${limited}`) });
    await expect(link).toContainText('Limited');
    await expect(projects.getByRole('link', { name: new RegExp(`^${first}`) })).toHaveCount(0);
    await link.click();
    await expect(scopePath(erin.page)).toContainText(limited);

    // She may not change anything there
    await erin.page.goto(`${projectPath}/admin/roles`);
    await expect(erin.page.getByRole('main').getByText('auth.roles.read')).toBeVisible();
  });

  test('13.5 Dana changes the details and the key; the old address still opens the project', async () => {
    const { page } = dana;
    const oldPath = limitedPath;
    await page.goto(`${limitedPath}/issues`);
    await openArea(page, 'Details');
    await expect(page).toHaveURL(/\/admin\/project$/);
    const details = page.getByRole('form', { name: 'Details' });
    await details.getByLabel('Project name').fill(renamed);
    await details.getByLabel('Key', { exact: true }).fill(newKey);
    await expect(details.getByText(/Links with the old key keep working/)).toBeVisible();
    await details.getByRole('button', { name: 'Save details' }).click();

    // This tab goes to the address with the new key, and the header shows the new name
    await expect(page).toHaveURL(new RegExp(`/projects/${newKey}/admin/project$`));
    await expect(scopePath(page)).toContainText(renamed);
    limitedPath = new URL(page.url()).pathname.replace(/\/admin\/project$/, '');

    // A link with the old key opens the project, under the new key
    await page.goto(`${oldPath}/issues`);
    await expect(page).toHaveURL(new RegExp(`/projects/${newKey}/issues$`));
    await expect(scopePath(page)).toContainText(renamed);
  });

  test('13.6 Dana makes it Private, and Erin cannot open it; Open, and she can', async () => {
    const { page } = dana;
    await page.goto(`${limitedPath}/admin/project`);
    const access = page.getByRole('region', { name: 'Access' });
    await pickOption(page, access, 'Who can open the project', 'Private');
    await access.getByRole('button', { name: 'Save access' }).click();
    await expect(access.getByRole('button', { name: 'Save access' })).toBeDisabled();

    await erin.page.goto(`${limitedPath}/issues`);
    await expect(erin.page.getByText(/does not exist, or you cannot open it/)).toBeVisible();

    await pickOption(page, access, 'Who can open the project', 'Open');
    await access.getByRole('button', { name: 'Save access' }).click();
    await expect(access.getByRole('button', { name: 'Save access' })).toBeDisabled();
    await erin.page.goto(`${limitedPath}/issues`);
    await expect(scopePath(erin.page)).toContainText(renamed);
    // She opened it under its old key before: the sidebar still has one entry for it, with its name now
    const erinSidebar = sidebar(erin);
    await expect(erinSidebar.getByRole('link', { name: new RegExp(`^${renamed}`) })).toHaveCount(1);
    await expect(erinSidebar.getByRole('link', { name: new RegExp(`^Limited ${runId}`) })).toHaveCount(0);

    // Erin may read the settings of a project she cannot change
    await erin.page.goto(`${limitedPath}/admin/project`);
    await expect(erin.page.getByRole('form', { name: 'Details' }).getByLabel('Project name')).toBeDisabled();
    await expect(erin.page.getByRole('region', { name: 'Access' }).getByRole('button', { name: 'Save access' })).toBeDisabled();
  });

  test('13.7 Dana deletes the project by typing its key', async () => {
    const { page } = dana;
    const scopeHeaders: string[] = [];
    page.on('request', (request) => {
      const scope = request.headers()['x-groundup-scope'];
      if (scope) {
        scopeHeaders.push(scope);
      }
    });
    await page.goto(`${limitedPath}/admin/project`);
    await page.getByRole('button', { name: 'Delete project…' }).click();
    const dialog = page.getByRole('dialog', { name: 'Delete project' });
    const confirm = dialog.getByRole('button', { name: 'Delete project', exact: true });
    await expect(confirm).toBeDisabled();
    await dialog.getByLabel('Project key').fill('NOPE');
    await expect(confirm).toBeDisabled();
    await dialog.getByLabel('Project key').fill(newKey.toLowerCase());
    // The delete names the project's id: nothing may ask in its scope afterwards
    const deleting = page.waitForRequest((request) => request.method() === 'DELETE' && /\/api\/projects\/[^/]+$/.test(new URL(request.url()).pathname));
    await confirm.click();
    const deletedScope = `project:${new URL((await deleting).url()).pathname.split('/').pop()}`;

    await expect(page).toHaveURL(/\/projects$/);
    await expect(page.getByRole('list', { name: 'Projects' }).getByRole('link', { name: new RegExp(`^${renamed}`) })).toHaveCount(0);
    await erin.page.goto(`${limitedPath}/issues`);
    await expect(erin.page.getByText(/does not exist, or you cannot open it/)).toBeVisible();

    // Its key is free again, and the new project is not taken for the deleted one (no reload in between)
    await page.getByRole('main').getByRole('button', { name: 'Create project' }).click();
    const create = page.getByRole('dialog', { name: 'Create project' });
    await create.getByLabel('Project name').fill(`Again ${runId}`);
    await create.getByLabel('Key', { exact: true }).fill(newKey);
    const created = page.waitForResponse((r) => r.url().endsWith('/api/projects') && r.request().method() === 'POST');
    await create.getByRole('button', { name: 'Create', exact: true }).click();
    const newId = ((await (await created).json()) as { data: { id: string } }).data.id;
    const afterCreate = scopeHeaders.length;
    await expect(page).toHaveURL(new RegExp(`/projects/${newKey}/issues$`));
    await expect(scopePath(page)).toContainText(`Again ${runId}`);
    await expect(sidebar(dana).getByRole('link', { name: new RegExp(`^Again ${runId}`) })).toHaveCount(1);
    await expect(sidebar(dana).getByRole('link', { name: new RegExp(`^${renamed}`) })).toHaveCount(0);
    await page.waitForLoadState('networkidle');
    // Nothing this tab asks for after that is in the deleted project; the new one's pages are in the new one. (The
    // sidebar also asks about the other projects it lists, for their ••• (GU-165), so those may appear too.)
    const projectScopes = scopeHeaders.slice(afterCreate - 1).filter((scope) => scope.startsWith('project:'));
    expect(projectScopes).toContain(`project:${newId}`);
    expect(projectScopes).not.toContain(deletedScope);
  });});

/** The key shown under a project's name in the Projects page: `WEB · Private`. */
async function keyOf(list: Locator, name: string): Promise<string> {
  const text = await list.getByRole('link', { name: new RegExp(`^${name}`) }).innerText();
  const match = /\b([A-Z][A-Z0-9]{1,9}) ·/.exec(text);
  if (!match) {
    throw new Error(`No key found in "${text}"`);
  }
  return match[1]!;
}
