import { expect, test, type Locator, type Page } from '@playwright/test';
import {
  createPolicy,
  createRole,
  createWorkspace,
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
  const privateWorkspace = `Private ${runId}`;
  const sharedWorkspace = `Shared ${runId}`;
  const openWorkspace = `Open ${runId}`;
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
    await createPolicy(page, 'Workspace readers', ['settings.read']);
    await openArea(page, 'Policies');
    await createPolicy(page, 'Workspace editors', ['settings.read', 'settings.manage']);
    await createWorkspaceRole(page, 'Workspace Viewer', 'Workspace readers (1 allowed · 0 denied)');
    await createWorkspaceRole(page, 'Workspace Editor', 'Workspace editors (2 allowed · 0 denied)');
    await openArea(page, 'Roles');
    await createRole(page, 'Member', `People in ${organization}`);
    await inviteAndAccept(ann, ben, 'Member');
  });

  test('10.2 Ann creates three projects and opens two of them to the organization', async () => {
    const { page } = ann;
    for (const name of [privateWorkspace, sharedWorkspace, openWorkspace]) {
      await page.goto(`${orgPath}/for-you`);
      paths.set(name, await createWorkspace(page, organization, name));
    }

    await page.goto(paths.get(privateWorkspace)!);
    await openArea(page, 'Access');
    await expect(accessNote(page)).toContainText('Private');

    await setAccess(page, organization, paths.get(sharedWorkspace)!, 'Workspace Viewer');
    await expect(accessNote(page)).toContainText(`Every member of ${organization} has the Workspace Viewer role in ${sharedWorkspace}`);
    await setAccess(page, organization, paths.get(openWorkspace)!, 'Workspace Editor');
    await expect(accessNote(page)).toContainText('Workspace Editor');
  });

  test('10.3 Ben finds the shared and open projects, not the private one', async () => {
    const { page } = ben;
    await expectFound(page, orgPath, privateWorkspace, false);
    await expectFound(page, orgPath, sharedWorkspace, true);
    await expectFound(page, orgPath, openWorkspace, true);
  });

  test('10.4 Ben reads the shared project and changes the open one', async () => {
    const { page } = ben;
    await page.goto(`${paths.get(sharedWorkspace)!}/admin/settings/demo.count`);
    const shared = scopeRow(page, sharedWorkspace);
    await expect(shared).toContainText('you cannot change it here');
    await expect(shared.getByLabel('Count')).toHaveCount(0);

    // The open project's own row is editable for him
    await page.goto(`${paths.get(openWorkspace)!}/admin/settings/demo.count`);
    await expect(scopeRow(page, openWorkspace).getByLabel('Count')).toBeVisible();

    // The shared project's members list: the notice names the role he has there and what it lacks
    await page.goto(`${paths.get(sharedWorkspace)!}/admin/members`);
    await expect(page.getByText(
      `You have the Workspace Viewer role in ${sharedWorkspace} as a member of ${organization}. It does not include auth.members.read.`,
    )).toBeVisible();
  });

  test('10.5 Ann makes the shared project private; Ben loses it on his next page', async () => {
    await setAccess(ann.page, organization, paths.get(sharedWorkspace)!, 'No access (private)');
    await expect(accessNote(ann.page)).toContainText('Private');

    await ben.page.goto(`${paths.get(sharedWorkspace)!}/admin/settings/demo.count`);
    await expect(scopeRow(ben.page, sharedWorkspace)).toHaveCount(0);
    await expectFound(ben.page, orgPath, sharedWorkspace, false);
  });

  /** A role owned by the organization, given in each project, with one policy. */
  async function createWorkspaceRole(page: Page, name: string, policy: string): Promise<void> {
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
async function setAccess(page: Page, organization: string, workspacePath: string, choice: string): Promise<void> {
  await page.goto(workspacePath);
  await openArea(page, 'Access');
  await pickOption(page, page.getByRole('main'), `Members of ${organization}`, choice);
  await page.getByRole('button', { name: 'Save' }).click();
}

/** The Access page's sentence about who can open the scope. */
function accessNote(page: Page): Locator {
  return page.getByRole('main').getByRole('alert').first();
}

/**
 * Checks whether the sidebar's project search finds a project (GU-117): it waits for the search's
 * answer (the search runs after a short pause), then for the link or its absence.
 */
async function expectFound(page: Page, orgPath: string, name: string, found: boolean): Promise<void> {
  await page.goto(`${orgPath}/for-you`);
  const sidebar = page.getByRole('navigation', { name: 'Work' });
  const answered = page.waitForResponse((r) => r.url().includes('/children') && r.url().includes('SearchTerm='));
  await sidebar.getByLabel('Find a project').fill(name);
  await answered;
  const link = sidebar.getByRole('link', { name: new RegExp(`^${escape(name)}`) });
  if (found) {
    await expect(link).toBeVisible();
  } else {
    await expect(link).toHaveCount(0);
  }
}
/** A scope's row on a setting's page, by its name. */
function scopeRow(page: Page, name: string): Locator {
  return page.getByRole('group', { name: `${name} (workspace)`, exact: true });
}
