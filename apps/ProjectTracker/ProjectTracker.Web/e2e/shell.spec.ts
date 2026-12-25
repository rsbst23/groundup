import { expect, test, type Page } from '@playwright/test';
import { createProject, createRole, expectWhere, goHome, inviteAndAccept, openArea, openBrowser, pickOption, signUpWithOrganization } from './support/app';
import { newUser, runId } from './support/users';

const sidebarOf = (page: Page) => page.getByRole('navigation', { name: 'Work' });

/**
 * The app shell (GU-165, `.kiro/specs/ui-modernization/gu-165-shell/`): the organization switcher, the account menu
 * and the developer panel (PR 1); the sidebar and the project header (PR 2).
 */

test.describe('Shell: the top bar', () => {
  test('The switcher lists the organizations, marks the current one, and offers Create an organization', async ({ browser }) => {
    const person = await openBrowser(browser, newUser('ShellSwitch'));
    const { page } = person;
    const organization = `Shell Switch ${runId}`;
    await signUpWithOrganization(person, organization);
    const switcher = page.getByRole('banner').getByRole('button', { name: `Organization: ${organization}` });
    await expect(switcher).toBeVisible();
    await switcher.click();
    const menu = page.getByRole('menu', { name: 'Organizations' });
    await expect(menu.getByRole('menuitemradio', { name: organization })).toHaveAttribute('aria-checked', 'true');
    await menu.getByRole('menuitem', { name: 'Create an organization' }).click();
    await expect(page).toHaveURL(/\/welcome$/);
    await expect(page.getByRole('heading', { name: 'Create your organization' })).toBeVisible();
    // Its organizations come first, each a link to its For you
    await expect(page.getByRole('list', { name: 'Your organizations' }).getByRole('link', { name: organization })).toBeVisible();
    await person.context.close();
  });

  test('The account menu has Profile and sessions, Theme and Sign out, and no organization switching', async ({ browser }) => {
    const person = await openBrowser(browser, newUser('ShellAccount'));
    const { page } = person;
    await signUpWithOrganization(person, `Shell Account ${runId}`);
    await page.getByRole('banner').getByRole('button', { name: 'Account', exact: true }).click();
    const menu = page.getByRole('menu', { name: 'Account', exact: true });
    await expect(menu.getByRole('menuitem', { name: 'Profile and sessions' })).toBeVisible();
    await expect(menu.getByRole('menuitemradio', { name: 'System' })).toBeVisible();
    await expect(menu.getByRole('menuitem', { name: /^Sign out/ })).toBeVisible();
    await expect(menu.getByText('Switch organization')).toHaveCount(0);
    await person.context.close();
  });

  test('The developer panel shows the requests and opens the development pages', async ({ browser }) => {
    const person = await openBrowser(browser, newUser('ShellTools'));
    const { page } = person;
    // In an organization, so the gear has its Organization section
    await signUpWithOrganization(person, `Shell Tools ${runId}`);
    // The gear has no Developer section any more
    await page.getByRole('banner').getByRole('button', { name: 'Settings', exact: true }).click();
    await expect(page.getByRole('menu', { name: 'Settings', exact: true }).getByText('Developer')).toHaveCount(0);
    await page.keyboard.press('Escape');
    await page.getByRole('banner').getByRole('button', { name: 'Developer tools' }).click();
    const panel = page.getByRole('dialog', { name: 'Developer tools' });
    await expect(panel.getByRole('tab', { name: 'Requests', selected: true })).toBeVisible();
    // The page's own calls were recorded
    await expect(panel.getByRole('table', { name: 'Requests' }).getByRole('row', { name: /\/auth\/me/ }).first()).toBeVisible();
    await panel.getByRole('tab', { name: 'Mailbox' }).click();
    await expect(page).toHaveURL(/\/mailbox$/);
    await expect(panel).toBeHidden();
    await person.context.close();
  });
});

test.describe('Shell: the sidebar', () => {
  test('It collapses with the toggle and with Ctrl [, and stays collapsed after a reload', async ({ browser }) => {
    const person = await openBrowser(browser, newUser('ShellSide'));
    const { page } = person;
    await page.setViewportSize({ width: 1400, height: 900 });
    await signUpWithOrganization(person, `Shell Side ${runId}`);
    const forYou = sidebarOf(page).getByRole('link', { name: 'For you' });
    await expect(forYou).toContainText('For you');
    await page.getByRole('banner').getByRole('button', { name: 'Collapse sidebar' }).click();
    // Collapsed: icons only, the label is the link's name and its tooltip
    await expect(forYou).not.toContainText('For you');
    await expect(page.getByRole('banner').getByRole('button', { name: 'Expand sidebar' })).toHaveAttribute('aria-expanded', 'false');
    await page.reload();
    await expect(sidebarOf(page).getByRole('link', { name: 'For you' })).not.toContainText('For you');
    // Ctrl [ outside a field (after a reload, nothing has the focus) expands it again
    await page.keyboard.press('Control+BracketLeft');
    await expect(sidebarOf(page).getByRole('link', { name: 'For you' })).toContainText('For you');
    await person.context.close();
  });

  test('On a phone it is a drawer that the toggle opens', async ({ browser }) => {
    const person = await openBrowser(browser, newUser('ShellPhone'));
    const { page } = person;
    await signUpWithOrganization(person, `Shell Phone ${runId}`);
    await page.setViewportSize({ width: 390, height: 800 });
    await expect(sidebarOf(page)).toBeHidden();
    await page.getByRole('banner').getByRole('button', { name: 'Open sidebar' }).click();
    await expect(sidebarOf(page)).toBeVisible();
    // Following a link closes it
    await sidebarOf(page).getByRole('link', { name: 'Recent' }).click();
    await expect(page).toHaveURL(/\/recent$/);
    await expect(sidebarOf(page)).toBeHidden();
    await person.context.close();
  });

  test("A project's ••• has Project settings for who may change it, and is absent for a viewer", async ({ browser }) => {
    const dana = await openBrowser(browser, newUser('ShellDana'));
    const ben = await openBrowser(browser, newUser('ShellBen'));
    const organization = `Shell Projects ${runId}`;
    const project = `Shell Limited ${runId}`;
    await signUpWithOrganization(dana, organization);
    // A Limited project: every member sees it, as a Project Viewer
    await sidebarOf(dana.page).getByRole('button', { name: 'Create project' }).click();
    const dialog = dana.page.getByRole('dialog', { name: 'Create project' });
    await dialog.getByLabel('Project name').fill(project);
    await expect(dialog.getByLabel('Key', { exact: true })).not.toHaveValue('');
    await pickOption(dana.page, dialog, 'Access', 'Limited');
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();
    await expect(dana.page).toHaveURL(/\/projects\/[A-Z0-9]+\/issues$/);

    // Dana created it, so she is its Project Admin
    const danaRow = sidebarOf(dana.page).getByRole('link', { name: project });
    await danaRow.hover();
    await sidebarOf(dana.page).getByRole('button', { name: `Actions for ${project}` }).click();
    await dana.page.getByRole('menu', { name: `Actions for ${project}` }).getByRole('menuitem', { name: 'Project settings' }).click();
    await expect(dana.page).toHaveURL(/\/projects\/[A-Z0-9]+\/admin\/project$/);

    // A role with no permissions: Ben's only access to the project is the Limited project's Project Viewer
    await goHome(dana.page);
    await openArea(dana.page, 'Roles');
    await createRole(dana.page, 'Member', `People in ${organization}`);
    await inviteAndAccept(dana, ben, 'Member');
    await ben.page.goto('/');
    const benRow = sidebarOf(ben.page).getByRole('link', { name: project });
    await expect(benRow).toBeVisible();
    await benRow.hover();
    // GU-122: everyone's ••• has Star project, as Jira's; Project settings only for those who may change the project
    await sidebarOf(ben.page).getByRole('button', { name: `Actions for ${project}` }).click();
    await expect(ben.page.getByRole('menu', { name: `Actions for ${project}` }).getByRole('menuitem')).toHaveText(['Star project']);
    await ben.page.keyboard.press('Escape');
    await dana.context.close();
    await ben.context.close();
  });
});
test.describe('Shell: the project header', () => {
  test('A project page has the breadcrumb, its actions and the Issues tab', async ({ browser }) => {
    const person = await openBrowser(browser, newUser('ShellHead'));
    const { page } = person;
    const organization = `Shell Head ${runId}`;
    const project = `Shell Header ${runId}`;
    await signUpWithOrganization(person, organization);
    await createProject(page, organization, project);
    await expectWhere(page, { organization, project });
    const main = page.getByRole('main');
    await expect(main.getByRole('heading', { level: 1, name: project })).toBeVisible();
    await expect(main.getByRole('tablist', { name: 'Project views' }).getByRole('tab', { name: 'Issues', selected: true })).toBeVisible();
    // Project actions: Project settings (GU-166), which opens on Details, in the area's menu without the project header
    await main.getByRole('button', { name: 'Project actions' }).click();
    await page.getByRole('menu', { name: 'Project actions' }).getByRole('menuitem', { name: 'Project settings', exact: true }).click();
    await expect(page).toHaveURL(/\/admin\/project$/);
    const settings = page.getByRole('navigation', { name: 'Project settings' });
    await expect(settings.getByRole('link', { name: 'Details' })).toHaveAttribute('aria-current', 'page');
    await expect(main.getByRole('tablist', { name: 'Project views' })).toHaveCount(0);
    // Back to the project goes to its Issues
    await settings.getByRole('link', { name: `Back to ${project}` }).click();
    await expect(page).toHaveURL(/\/issues$/);
    await expect(main.getByRole('tab', { name: 'Issues', selected: true })).toBeVisible();
    // The breadcrumb's Projects is the organization's Projects page
    await main.getByRole('navigation', { name: 'Breadcrumb' }).getByRole('link', { name: 'Projects' }).click();
    await expect(page.getByRole('heading', { name: `Projects in ${organization}` })).toBeVisible();
    await expectWhere(page, { organization, project: null });
    await person.context.close();
  });
});