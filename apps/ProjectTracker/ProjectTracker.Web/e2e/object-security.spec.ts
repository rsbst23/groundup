import { expect, test, type Page } from '@playwright/test';
import {
  createPolicy,
  createProject,
  createRole,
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
 * TESTING.md Part 20: object-level security (GU-40). Ann founds an organization with a project and gives it areas:
 * Frontend, and Backend with Payments inside it. Project Member has "Issue worker" on Frontend and Backend; Dana is a
 * Project Member and works there. Carl, a Project Viewer, sees only the issues without an area until Project Viewer
 * gets "Issue reader" on Backend. Ann, the project's admin, sees an area's issues only through a grant. The assignee
 * picker leaves out who could not see the issue, and the list filters by area. Every run uses new people and names.
 */
test.describe.serial('Part 20: object-level security', () => {
  const organization = `E2E Areas ${runId}`;
  const projectName = `Shop ${runId}`;
  let ann: Person;
  let dana: Person;
  let carl: Person;
  let orgPath: string;
  let projectPath: string;
  let key: string;

  test.beforeAll(async ({ browser }) => {
    ann = await openBrowser(browser, newUser('Ann'));
    dana = await openBrowser(browser, newUser('Dana'));
    carl = await openBrowser(browser, newUser('Carl'));
  });

  test.afterAll(async () => {
    await ann?.context.close().catch(() => undefined);
    await dana?.context.close().catch(() => undefined);
    await carl?.context.close().catch(() => undefined);
  });

  const titles = async (page: Page) => {
    const rows = page.getByRole('region', { name: 'Issues' }).getByRole('row');
    // The header row and the rows, once the list has loaded
    await expect(rows.nth(1)).toBeVisible();
    const cells = await rows.allInnerTexts();
    return cells.slice(1).map((row) => row.split('\t')[2]?.trim() ?? row);
  };

  const openIssues = async (page: Page) => {
    await page.goto(`${projectPath}/issues`);
    await expect(page.getByRole('region', { name: 'Issues' })).toBeVisible();
  };

  const selectArea = async (page: Page, name: string) => {
    await page.getByRole('list', { name: 'Area tree' }).getByRole('button', { name, exact: true }).click();
    await expect(page.getByRole('region', { name: `Area ${name}` })).toBeVisible();
  };

  const grant = async (page: Page, area: string, role: string, policy: string) => {
    await selectArea(page, area);
    const panel = page.getByRole('region', { name: `Area ${area}` });
    await panel.getByRole('button', { name: 'Grant…' }).click();
    const dialog = page.getByRole('dialog', { name: `Grant on ${area}` });
    await pickOption(page, dialog, 'Role', role);
    await pickOption(page, dialog, 'Policy', policy);
    await dialog.getByRole('button', { name: 'Grant', exact: true }).click();
    await expect(dialog).toBeHidden();
    await expect(panel.getByRole('table', { name: 'Grants' }).getByRole('row').filter({ hasText: role }).filter({ hasText: policy })).toContainText('This area');
  };

  const createIssue = async (person: Person, title: string, area: string | null) => {
    const { page } = person;
    await openIssues(page);
    await page.getByRole('main').getByRole('button', { name: 'Create issue' }).click();
    const dialog = page.getByRole('dialog', { name: 'Create issue' });
    await dialog.getByLabel('Title').fill(title);
    if (area) {
      await pickOption(page, dialog, 'Area', area);
    }
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();
    await expect(dialog).toBeHidden();
  };

  const addToProject = async (person: Person, role: string) => {
    const { page } = ann;
    await page.goto(`${projectPath}/admin/members`);
    await page.getByRole('button', { name: 'Add members' }).click();
    const dialog = page.getByRole('dialog', { name: `Add members to ${projectName}` });
    await dialog.getByRole('listitem').filter({ hasText: person.user.email }).getByRole('button').click();
    await pickOption(page, dialog, 'Give them a role (optional)', role);
    await dialog.getByRole('button', { name: 'Add 1 person' }).click();
    await expect(dialog).toBeHidden();
    await expect(page.getByRole('row', { name: new RegExp(`${person.user.first} E2E`) })).toContainText(role);
  };

  test('Setup: Ann founds the organization, its policies and people', async () => {
    const { page } = ann;
    await signUpWithOrganization(ann, organization);
    orgPath = await organizationPath(page, organization);
    await openArea(page, 'Roles');
    await createRole(page, 'Member', `People in ${organization}`);
    await page.goto(`${orgPath}/admin/policies`);
    await createPolicy(page, 'Issue worker', ['projects.issues.read', 'projects.issues.create', 'projects.issues.update']);
    await page.goto(`${orgPath}/admin/policies`);
    await createPolicy(page, 'Issue reader', ['projects.issues.read']);
    await inviteAndAccept(ann, dana, 'Member');
    await inviteAndAccept(ann, carl, 'Member');
    projectPath = await createProject(page, organization, projectName);
    key = projectPath.split('/').pop()!;
    await addToProject(dana, 'Project Member');
    await addToProject(carl, 'Project Viewer');
  });

  test('20.1 Project settings › Areas: Frontend, and Backend with Payments inside', async () => {
    const { page } = ann;
    await openArea(page, 'Areas');
    await expect(page.getByRole('heading', { name: `Areas of ${projectName}` })).toBeVisible();
    await expect(page.getByRole('region', { name: 'Who can see issues' })).toContainText('Explicit');
    for (const name of ['Frontend', 'Backend']) {
      await page.getByRole('button', { name: 'Add area' }).click();
      const dialog = page.getByRole('dialog', { name: 'Add area' });
      await dialog.getByLabel('Name').fill(name);
      await dialog.getByRole('button', { name: 'Add', exact: true }).click();
      await expect(dialog).toBeHidden();
    }
    await selectArea(page, 'Backend');
    await page.getByRole('region', { name: 'Area Backend' }).getByRole('button', { name: 'Add inside' }).click();
    const inside = page.getByRole('dialog', { name: 'Add area' });
    await expect(inside.getByLabel('Inside')).toHaveText('Backend');
    await inside.getByLabel('Name').fill('Payments');
    await inside.getByRole('button', { name: 'Add', exact: true }).click();
    await expect(inside).toBeHidden();
    await expect(page.getByRole('list', { name: 'Area tree' }).getByRole('button')).toHaveText(['Frontend', 'Backend', 'Payments']);
    await expect(page.getByRole('region', { name: 'Area Payments' })).toContainText('Backend › Payments');
  });

  test('20.2 Ann grants Project Member "Issue worker" on Frontend and Backend; Payments inherits it', async () => {
    const { page } = ann;
    await grant(page, 'Frontend', 'Project Member', 'Issue worker');
    await grant(page, 'Backend', 'Project Member', 'Issue worker');
    await selectArea(page, 'Payments');
    const inherited = page.getByRole('region', { name: 'Area Payments' }).getByRole('table', { name: 'Grants' }).getByRole('row').filter({ hasText: 'Project Member' });
    await expect(inherited).toContainText('Backend');
    await expect(inherited.getByRole('button', { name: /^Revoke/ })).toHaveCount(0);
  });

  test('20.3 Issues in the areas: Dana works there, Ann only outside them', async () => {
    await createIssue(ann, 'Readme', null);
    await createIssue(dana, 'Login button', 'Frontend');
    await createIssue(dana, 'Refund', 'Payments');
    expect(await titles(dana.page)).toEqual(expect.arrayContaining(['Readme', 'Login button', 'Refund']));
    // Ann has no grant on an area: the Area picker offers none, and the list hides the areas' issues
    await openIssues(ann.page);
    expect(await titles(ann.page)).toEqual(['Readme']);
  });

  test('20.4 Carl sees only the issues without an area; an area’s issue does not open for him', async () => {
    const { page } = carl;
    await openIssues(page);
    expect(await titles(page)).toEqual(['Readme']);
    await page.goto(`${projectPath}/issues?selectedIssue=${key}-3`);
    await expect(page.getByText(`${key}-3 does not exist, or you cannot open it.`)).toBeVisible();
  });

  test('20.4 (step 3) Project Viewer gets "Issue reader" on Backend: Carl sees Payments too', async () => {
    await ann.page.goto(`${projectPath}/admin/areas`);
    await grant(ann.page, 'Backend', 'Project Viewer', 'Issue reader');
    await openIssues(carl.page);
    expect((await titles(carl.page)).sort()).toEqual(['Readme', 'Refund']);
  });

  test('20.5 The assignee picker leaves out who could not see the issue', async () => {
    const { page } = dana;
    await page.goto(`${projectPath}/issues?selectedIssue=${key}-3`);
    const issue = page.getByRole('region', { name: `Issue ${key}-3` });
    const searched = page.waitForResponse((r) => r.url().includes('/assignees') && r.url().includes('searchTerm=Ann'));
    await issue.getByLabel('Assignee').fill('Ann');
    expect(((await (await searched).json()) as { data: unknown[] }).data).toEqual([]);
    await issue.getByLabel('Assignee').fill('Car');
    await page.getByRole('option', { name: /^Carl/ }).click();
    await issue.getByRole('button', { name: 'Save', exact: true }).click();
    await expect(page.getByRole('region', { name: 'Issues' }).getByRole('row', { name: new RegExp(`^${key}-3 `) })).toContainText('Carl');
  });

  test('20.6 The list filters by area', async () => {
    const { page } = dana;
    await openIssues(page);
    await page.getByRole('button', { name: 'Filter Area' }).click();
    // The list reloads under the panel as the address changes: click, then look at the chip, not the box
    await page.getByRole('dialog', { name: 'Filter Area' }).getByLabel('Payments').click();
    await page.keyboard.press('Escape');
    await expect(page.getByLabel('Active filters')).toContainText('Area: Payments');
    await expect.poll(() => titles(page)).toEqual(['Refund']);
  });
});
