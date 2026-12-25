import { expect, test, type Page } from '@playwright/test';
import { createProject, createRole, escape, goHome, inviteAndAccept, openArea, openBrowser, organizationPath, pickOption, signUpWithOrganization, type Person } from './support/app';
import { newUser, runId } from './support/users';

/**
 * Starred (GU-122, `.kiro/specs/ui-modernization/gu-122-recent-starred/`), as Jira's: star a project from its header, the
 * sidebar's ••• or the Projects page; starred projects come first in the sidebar; the Starred page lists them oldest
 * first and removes them; a project the person can no longer open, or that was deleted, leaves the list. Recent is PR 3's
 * part of this file.
 */
const sidebar = (page: Page) => page.getByRole('navigation', { name: 'Work' });
const sidebarProjects = (page: Page) => sidebar(page).getByRole('link').filter({ hasNotText: /^(For you|Recent|Starred|View all projects.*)$/ });
const header = (page: Page) => page.getByRole('main');
const starredList = (page: Page) => page.getByRole('list', { name: 'Starred projects' });

/** Clicks a star control and waits until the server has the change: the screen changes at once, before it does. */
async function starChange(page: Page, click: () => Promise<void>): Promise<void> {
  const saved = page.waitForResponse(
    (r) => /\/api\/stars\/projects\/[^/]+$/.test(new URL(r.url()).pathname) && ['PUT', 'DELETE'].includes(r.request().method()),
  );
  await click();
  expect((await saved).ok()).toBe(true);
}

test.describe.serial('Starred', () => {
  const organization = `Stars ${runId}`;
  const alpha = `Alpha ${runId}`;
  const beta = `Beta ${runId}`;
  const gamma = `Gamma ${runId}`;
  let admin: Person;
  let member: Person;
  let orgPath = '';
  let alphaPath = '';

  test.beforeAll(async ({ browser }) => {
    admin = await openBrowser(browser, newUser('StarsAdmin'));
    member = await openBrowser(browser, newUser('StarsMember'));
    await signUpWithOrganization(admin, organization);
    orgPath = await organizationPath(admin.page, organization);
    alphaPath = await createProject(admin.page, organization, alpha);
    await createProject(admin.page, organization, beta);
    await createProject(admin.page, organization, gamma);
  });

  test.afterAll(async () => {
    await admin?.context.close();
    await member?.context.close();
  });

  test("Star from the project's header: the button says so, and the project comes first in the sidebar", async () => {
    const { page } = admin;
    await page.goto(`${alphaPath}/issues`);
    // Recent: Alpha was opened last, then Gamma, Beta
    const star = header(page).getByRole('button', { name: 'Star project' });
    await expect(star).toHaveAttribute('aria-pressed', 'false');
    await starChange(page, () => star.click());
    const remove = header(page).getByRole('button', { name: 'Remove star' });
    await expect(remove).toHaveAttribute('aria-pressed', 'true');
    // It stays after a reload (kept on the server)
    await page.reload();
    await expect(header(page).getByRole('button', { name: 'Remove star' })).toBeVisible();
    await expect(sidebar(page).getByRole('img', { name: 'Starred' })).toHaveCount(1);
    await expect(sidebarProjects(page).first()).toHaveText(new RegExp(alpha));
  });

  test("Star from the sidebar's •••, and from the Projects page", async () => {
    const { page } = admin;
    await goHome(page);
    const gammaRow = sidebar(page).getByRole('link', { name: gamma });
    await gammaRow.hover();
    await sidebar(page).getByRole('button', { name: `Actions for ${gamma}` }).click();
    await starChange(page, () => page.getByRole('menu', { name: `Actions for ${gamma}` }).getByRole('menuitem', { name: 'Star project' }).click());
    await expect(sidebar(page).getByRole('img', { name: 'Starred' })).toHaveCount(2);

    await page.goto(`${orgPath}/projects`);
    await starChange(page, () => header(page).getByRole('button', { name: `Star ${beta}` }).click());
    await expect(header(page).getByRole('button', { name: `Remove star from ${beta}` })).toHaveAttribute('aria-pressed', 'true');

    // The sidebar: the starred ones first, oldest star first
    await expect(sidebarProjects(page)).toHaveText([new RegExp(alpha), new RegExp(gamma), new RegExp(beta)]);
  });

  test('The Starred page lists them oldest first and removes a star', async () => {
    const { page } = admin;
    await sidebar(page).getByRole('link', { name: 'Starred', exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`${escape(orgPath)}/starred$`));
    await expect(page.getByRole('heading', { name: 'Starred' })).toBeVisible();
    await expect(starredList(page).getByRole('link')).toHaveText([new RegExp(alpha), new RegExp(gamma), new RegExp(beta)]);

    await starChange(page, () => starredList(page).getByRole('button', { name: `Remove star from ${gamma}` }).click());
    await expect(starredList(page).getByRole('link')).toHaveText([new RegExp(alpha), new RegExp(beta)]);
    await page.reload();
    await expect(starredList(page).getByRole('link')).toHaveText([new RegExp(alpha), new RegExp(beta)]);

    // A row opens the project's issues
    await starredList(page).getByRole('link', { name: new RegExp(alpha) }).click();
    await expect(page).toHaveURL(new RegExp(`${escape(alphaPath)}/issues$`));
  });

  test('A member who can no longer open a project no longer sees its star', async () => {
    await goHome(admin.page);
    await openArea(admin.page, 'Roles');
    await createRole(admin.page, 'Member', `People in ${organization}`);
    await inviteAndAccept(admin, member, 'Member');
    const setAccess = async (level: string) => {
      await admin.page.goto(`${alphaPath}/admin/project`);
      const access = admin.page.getByRole('region', { name: 'Access' });
      await pickOption(admin.page, access, 'Who can open the project', level);
      await access.getByRole('button', { name: 'Save access' }).click();
      await expect(access.getByRole('button', { name: 'Save access' })).toBeDisabled();
    };
    await setAccess('Limited');

    const { page } = member;
    await page.goto(`${alphaPath}/issues`);
    await starChange(page, () => header(page).getByRole('button', { name: 'Star project' }).click());
    await expect(header(page).getByRole('button', { name: 'Remove star' })).toBeVisible();

    await setAccess('Private');
    await page.goto(`${orgPath}/starred`);
    await expect(page.getByText('Projects you star show here.', { exact: false })).toBeVisible();
    await expect(starredList(page)).toHaveCount(0);
  });

  test("A deleted project's star is gone", async () => {
    const { page } = admin;
    const betaPath = `${orgPath}/projects/${await keyOf(page, beta)}`;
    await page.goto(`${betaPath}/issues`);
    await header(page).getByRole('button', { name: 'Project actions' }).click();
    await page.getByRole('menu', { name: 'Project actions' }).getByRole('menuitem', { name: /^Delete project/ }).click();
    const dialog = page.getByRole('dialog', { name: 'Delete project' });
    await dialog.getByLabel('Project key').fill(betaPath.split('/').pop()!);
    await dialog.getByRole('button', { name: 'Delete project', exact: true }).click();
    await expect(page).toHaveURL(/\/projects$/);

    await page.goto(`${orgPath}/starred`);
    await expect(starredList(page).getByRole('link')).toHaveText([new RegExp(alpha)]);
    await expect(sidebar(page).getByRole('link', { name: beta })).toHaveCount(0);
  });
});

/** A project's key, from the API's project list (the session's organization). */
async function keyOf(page: Page, name: string): Promise<string> {
  const projects = (await (await page.request.get(`/api/projects?pageSize=100&searchTerm=${encodeURIComponent(name)}`)).json()) as {
    data: { items: { name: string; key: string }[] };
  };
  const project = projects.data.items.find((p) => p.name === name);
  expect(project, `project ${name}`).toBeDefined();
  return project!.key;
}
