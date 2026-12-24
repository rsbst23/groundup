import { expect, test, type Locator, type Page } from '@playwright/test';
import {
  createPolicy,
  createRole,
  createProject,
  escape,
  inviteAndAccept,
  openArea,
  openBrowser,
  organizationPath,
  pickOption,
  signUpWithOrganization,
  type Person,
} from './support/app';
import { newUser, runId } from './support/users';

/**
 * TESTING.md Part 10: implicit access (GU-116), on the addresses of GU-117. Ann's organization has three projects: Private
 * (no access for the organization), Shared (members are Viewers: they may read its settings) and Open
 * (members are Editors: they may change them). Ben is a member of the organization only.
 */
test.describe.serial('Part 10: implicit access', () => {
  const organization = `E2E Access ${runId}`;
  const privateProject = `Private ${runId}`;
  const sharedProject = `Shared ${runId}`;
  const openProject = `Open ${runId}`;
  let ann: Person;
  let ben: Person;
  const paths = new Map<string, string>();
  let orgPath: string;

  test.beforeAll(async ({ browser }) => {
    ann = await openBrowser(browser, newUser('Ann'));
    ben = await openBrowser(browser, newUser('Ben'));
  });

  test.afterAll(async () => {
    await ann?.context.close().catch(() => undefined);
    await ben?.context.close().catch(() => undefined);
  });

  test('10.1 Ann sets up roles for each project, and Ben joins the organization', async () => {
    const { page } = ann;
    await signUpWithOrganization(ann, organization);
    orgPath = await organizationPath(page, organization);
    await openArea(page, 'Policies');
    await createPolicy(page, 'Project readers', ['settings.read']);
    await openArea(page, 'Policies');
    await createPolicy(page, 'Project editors', ['settings.read', 'settings.update']);
    await createProjectRole(page, 'Case Viewer', 'Project readers (1 allowed · 0 denied)');
    await createProjectRole(page, 'Project Editor', 'Project editors (2 allowed · 0 denied)');
    await openArea(page, 'Roles');
    await createRole(page, 'Member', `People in ${organization}`);
    await inviteAndAccept(ann, ben, 'Member');
  });

  test('10.2 Ann creates three projects and opens two of them to the organization', async () => {
    const { page } = ann;
    for (const name of [privateProject, sharedProject, openProject]) {
      await page.goto(`${orgPath}/for-you`);
      paths.set(name, await createProject(page, organization, name));
    }

    await page.goto(paths.get(privateProject)!);
    await openArea(page, 'Access');
    await expect(accessNote(page)).toContainText('Private');

    await setAccess(page, organization, paths.get(sharedProject)!, 'Case Viewer');
    await expect(accessNote(page)).toContainText(`Every member of ${organization} has the Case Viewer role in ${sharedProject}`);
    await setAccess(page, organization, paths.get(openProject)!, 'Project Editor');
    await expect(accessNote(page)).toContainText('Project Editor');
  });

  test('10.3 Ben finds the shared and open projects, not the private one', async () => {
    const { page } = ben;
    await expectFound(page, orgPath, privateProject, false);
    await expectFound(page, orgPath, sharedProject, true);
    await expectFound(page, orgPath, openProject, true);
  });

  test('10.4 Ben reads the shared project and changes the open one', async () => {
    const { page } = ben;
    await page.goto(`${paths.get(sharedProject)!}/admin/settings/demo.count`);
    const shared = scopeRow(page, sharedProject);
    await expect(shared).toContainText('you cannot change it here');
    await expect(shared.getByLabel('Count')).toHaveCount(0);

    // The open project's own row is editable for him
    await page.goto(`${paths.get(openProject)!}/admin/settings/demo.count`);
    await expect(scopeRow(page, openProject).getByLabel('Count')).toBeVisible();

    // The shared project's members list: the notice names the role he has there and what it lacks
    await page.goto(`${paths.get(sharedProject)!}/admin/members`);
    await expect(page.getByText(
      `You have the Case Viewer role in ${sharedProject} as a member of ${organization}. It does not include auth.members.read.`,
    )).toBeVisible();
  });

  test('10.5 Ann makes the shared project private; Ben loses it on his next page', async () => {
    await setAccess(ann.page, organization, paths.get(sharedProject)!, 'No access (private)');
    await expect(accessNote(ann.page)).toContainText('Private');

    await ben.page.goto(`${paths.get(sharedProject)!}/admin/settings/demo.count`);
    await expect(scopeRow(ben.page, sharedProject)).toHaveCount(0);
    await expectFound(ben.page, orgPath, sharedProject, false);
  });

  /** A role owned by the organization, given in each project, with one policy. */
  async function createProjectRole(page: Page, name: string, policy: string): Promise<void> {
    await openArea(page, 'Roles');
    await createRole(page, name, new RegExp(`^People in each project under ${escape(organization)}`));
    await page.getByRole('button', { name: 'Attach policy' }).click();
    const dialog = page.getByRole('dialog', { name: `Attach a policy to ${name}` });
    await pickOption(page, dialog, 'Policy', policy);
    await dialog.getByRole('button', { name: 'Attach' }).click();
    await expect(dialog).toBeHidden();
  }
});

/** Sets a project's Access to a role (or "No access (private)"), from its Access page. */
async function setAccess(page: Page, organization: string, projectPath: string, choice: string): Promise<void> {
  await page.goto(projectPath);
  await openArea(page, 'Access');
  await pickOption(page, page.getByRole('main'), `Members of ${organization}`, choice);
  await page.getByRole('button', { name: 'Save' }).click();
}

/** The Access page's sentence about who can open the scope. */
function accessNote(page: Page): Locator {
  return page.getByRole('main').getByRole('alert').first();
}

/**
 * Checks whether the Projects page's search finds a project (GU-117; the sidebar has no search since GU-165): it
 * waits for the search's answer (the search runs after a short pause), then for the link or its absence.
 */
async function expectFound(page: Page, orgPath: string, name: string, found: boolean): Promise<void> {
  await page.goto(`${orgPath}/projects`);
  const main = page.getByRole('main');
  const answered = page.waitForResponse((r) => r.url().includes('/api/projects') && r.url().includes('searchTerm='));
  await main.getByLabel('Search').fill(name);
  await answered;
  const link = main.getByRole('list', { name: 'Projects' }).getByRole('link', { name: new RegExp(`^${escape(name)}`) });
  if (found) {
    await expect(link).toBeVisible();
  } else {
    await expect(link).toHaveCount(0);
  }
}
/** A scope's row on a setting's page, by its name. */
function scopeRow(page: Page, name: string): Locator {
  return page.getByRole('group', { name: `${name} (project)`, exact: true });
}
