import { expect, test, type Page } from '@playwright/test';
import { createProject, createRole, escape, goHome, inviteAndAccept, openArea, openBrowser, organizationPath, signIn, signUpWithOrganization, type Person } from './support/app';
import { newUser, runId, sam } from './support/users';

/**
 * The settings areas (GU-166, `.kiro/specs/ui-modernization/gu-166-settings-areas/`): Organization settings and Project
 * settings in the sidebar's place, only the pages a person may open (Q2), Organization settings in the gear for
 * administrators only (Q9). An enterprise organization's (no Join links, GU-162) is in `enterprise.spec.ts` 16B.3; an
 * organization's own host in `addresses.spec.ts` 11.5.
 */
const organizationMenu = (page: Page) => page.getByRole('navigation', { name: 'Organization settings' });
const projectMenu = (page: Page) => page.getByRole('navigation', { name: 'Project settings' });

test.describe.serial('Settings areas', () => {
  const organization = `Areas ${runId}`;
  const project = `Areas Web ${runId}`;
  let admin: Person;
  let member: Person;
  let orgPath = '';

  test.beforeAll(async ({ browser }) => {
    admin = await openBrowser(browser, newUser('AreasAdmin'));
    member = await openBrowser(browser, newUser('AreasMember'));
    await signUpWithOrganization(admin, organization);
    orgPath = await organizationPath(admin.page, organization);
  });

  test.afterAll(async () => {
    await admin?.context.close();
    await member?.context.close();
  });

  test('Organization settings: its groups in order, Back, and a detail page selects its page', async () => {
    const { page } = admin;
    await goHome(page);
    await page.getByRole('banner').getByRole('button', { name: 'Settings', exact: true }).click();
    await page.getByRole('menu', { name: 'Settings', exact: true }).getByRole('menuitem', { name: 'Organization settings' }).click();
    // A standard organization's settings open on their first page, Projects
    await expect(page).toHaveURL(new RegExp(`${escape(orgPath)}/admin/projects$`));
    const menu = organizationMenu(page);
    await expect(menu.getByRole('link')).toHaveText([
      `Back to ${organization}`,
      'Projects',
      'Members',
      'Invitations',
      'Join links',
      'Roles',
      'Policies',
      'Settings',
      'Audit log',
      'Events',
    ]);
    for (const group of ['Organization', 'People', 'Access control', 'Configuration', 'Activity']) {
      await expect(menu.getByRole('list', { name: group })).toBeVisible();
    }
    // No work sidebar on a settings page
    await expect(page.getByRole('navigation', { name: 'Work' })).toHaveCount(0);

    // A role's own page selects Roles
    await menu.getByRole('link', { name: 'Roles' }).click();
    await page.getByRole('main').getByRole('link', { name: 'Tenant Admin' }).click();
    await expect(page).toHaveURL(new RegExp(`${escape(orgPath)}/admin/roles/[0-9a-f-]+$`));
    await expect(menu.getByRole('link', { name: 'Roles' })).toHaveAttribute('aria-current', 'page');

    // Back goes to the organization's For you, with the work sidebar
    await menu.getByRole('link', { name: `Back to ${organization}` }).click();
    await expect(page).toHaveURL(new RegExp(`${escape(orgPath)}/for-you$`));
    await expect(page.getByRole('navigation', { name: 'Work' })).toBeVisible();
  });

  test('A member who may open no administration page: no Organization settings in the gear; by address, only what opens', async () => {
    await goHome(admin.page);
    await openArea(admin.page, 'Roles');
    await createRole(admin.page, 'Member', `People in ${organization}`);
    await inviteAndAccept(admin, member, 'Member');
    const { page } = member;
    // Projects and Settings open for every member, but do not make Organization settings appear (Q9): the gear has
    // Personal settings only
    await expect(page.getByRole('banner').getByRole('button', { name: `Organization: ${organization}` })).toBeVisible();
    await page.getByRole('banner').getByRole('button', { name: 'Settings', exact: true }).click();
    await expect(page.getByRole('menu', { name: 'Settings', exact: true }).getByRole('menuitem')).toHaveText(['Personal settings']);
    await page.keyboard.press('Escape');
    // A settings page opened by its address shows the pages the member may open, and no others (Q2)
    await page.goto(`${orgPath}/admin/projects`);
    await expect(organizationMenu(page).getByRole('link')).toHaveText([`Back to ${organization}`, 'Projects', 'Settings']);
  });

  test('Project settings from Project actions and from the sidebar: its pages, no project header, Back to the project', async () => {
    const { page } = admin;
    await goHome(page);
    await createProject(page, organization, project);
    const main = page.getByRole('main');
    await main.getByRole('button', { name: 'Project actions' }).click();
    await page.getByRole('menu', { name: 'Project actions' }).getByRole('menuitem', { name: 'Project settings' }).click();
    await expect(page).toHaveURL(/\/projects\/[A-Z0-9]+\/admin\/project$/);
    const menu = projectMenu(page);
    await expect(menu.getByRole('link')).toHaveText([`Back to ${project}`, 'Details', 'Areas', 'Members', 'Access', 'Roles', 'Policies', 'Settings']);
    await expect(menu.getByRole('link', { name: 'Details' })).toHaveAttribute('aria-current', 'page');
    await expect(main.getByRole('tablist', { name: 'Project views' })).toHaveCount(0);

    await menu.getByRole('link', { name: `Back to ${project}` }).click();
    await expect(page).toHaveURL(/\/projects\/[A-Z0-9]+\/issues$/);
    // The sidebar's ••• opens the same area
    const work = page.getByRole('navigation', { name: 'Work' });
    await work.getByRole('link', { name: project }).hover();
    await work.getByRole('button', { name: `Actions for ${project}` }).click();
    await page.getByRole('menu', { name: `Actions for ${project}` }).getByRole('menuitem', { name: 'Project settings' }).click();
    await expect(menu.getByRole('link', { name: 'Details' })).toHaveAttribute('aria-current', 'page');
  });

  test('The menu collapses as the sidebar does, and on a phone it is the drawer', async () => {
    const { page } = admin;
    await page.setViewportSize({ width: 1400, height: 900 });
    await page.goto(`${orgPath}/admin/roles`);
    const menu = organizationMenu(page);
    await page.getByRole('banner').getByRole('button', { name: 'Collapse sidebar' }).click();
    // Collapsed: icons named by their labels, the current one still marked; kept after a reload
    await expect(menu.getByRole('link', { name: 'Roles' })).toHaveAttribute('aria-current', 'page');
    await expect(menu.getByText('Organization settings', { exact: true })).toHaveCount(0);
    await page.reload();
    await expect(page.getByRole('banner').getByRole('button', { name: 'Expand sidebar' })).toBeVisible();
    await page.getByRole('banner').getByRole('button', { name: 'Expand sidebar' }).click();

    // A phone: the menu is in the drawer, which closes after a page is chosen
    await page.setViewportSize({ width: 390, height: 800 });
    await expect(menu).toHaveCount(0);
    await page.getByRole('banner').getByRole('button', { name: 'Open sidebar' }).click();
    await menu.getByRole('link', { name: 'Members' }).click();
    await expect(page).toHaveURL(new RegExp(`${escape(orgPath)}/admin/members$`));
    await expect(menu).toHaveCount(0);
    await page.setViewportSize({ width: 1280, height: 720 });
  });

  test('Personal settings: Profile, Back to your work, and the token details in the developer tools', async () => {
    const { page } = admin;
    await page.goto(`${orgPath}/for-you`);
    await page.getByRole('banner').getByRole('button', { name: 'Settings', exact: true }).click();
    await page.getByRole('menu', { name: 'Settings', exact: true }).getByRole('menuitem', { name: 'Personal settings' }).click();
    await expect(page).toHaveURL(/\/session$/);
    const menu = page.getByRole('navigation', { name: 'Personal settings' });
    await expect(menu.getByRole('link', { name: 'Profile' })).toHaveAttribute('aria-current', 'page');
    const main = page.getByRole('main');
    await expect(main.getByRole('heading', { name: 'Profile' })).toBeVisible();
    await expect(main.getByRole('row', { name: /^Email/ })).toContainText(admin.user.email);
    // The token's details are for developers: not on Profile, in the developer tools' Session tab
    await expect(main.getByRole('row', { name: /^User id/ })).toHaveCount(0);
    await page.getByRole('banner').getByRole('button', { name: 'Developer tools' }).click();
    const tools = page.getByRole('dialog', { name: 'Developer tools' });
    await tools.getByRole('tab', { name: 'Session' }).click();
    await expect(tools.getByRole('row', { name: /^User id/ })).toBeVisible();
    await expect(tools.getByRole('button', { name: 'Refresh token' })).toBeVisible();
    await tools.getByRole('button', { name: 'Close developer tools' }).click();
    // Back to the organization this tab was in
    await menu.getByRole('link', { name: 'Back to your work' }).click();
    await expect(page).toHaveURL(new RegExp(`${escape(orgPath)}/for-you$`));
  });
  test('System administration: the band, its groups, and Back to your work only once the tab was in an organization', async ({ browser }) => {
    const sammy = await openBrowser(browser, sam);
    try {
      const { page } = sammy;
      await signIn(sammy);
      await page.getByRole('banner').getByRole('button', { name: 'Settings', exact: true }).click();
      const gear = page.getByRole('menu', { name: 'Settings', exact: true });
      await expect(gear.getByRole('menuitem', { name: 'Personal settings' })).toBeVisible();
      await gear.getByRole('menuitem', { name: 'System administration' }).click();
      await expect(page).toHaveURL(/\/system\/admin\/organizations$/);
      const menu = page.getByRole('navigation', { name: 'System administration' });
      await expect(menu.getByText('System administration', { exact: true })).toBeVisible();
      await expect(menu.getByRole('link')).toHaveText([
        'Organizations',
        'Members',
        'Roles',
        'Policies',
        'Settings',
        'Setting definitions',
        'Sign-in keys',
        'Audit log',
        'Events',
      ]);
      for (const group of ['Organizations', 'People and access', 'Configuration', 'Activity']) {
        await expect(menu.getByRole('list', { name: group })).toBeVisible();
      }
      // This tab has not been in an organization: nowhere to go back to (G2)
      await expect(menu.getByRole('link', { name: 'Back to your work' })).toHaveCount(0);

      // After an organization, Back to your work goes to it (a System Admin opens any organization by its address)
      await page.goto(`${orgPath}/for-you`);
      await expect(page.getByRole('navigation', { name: 'Work' })).toBeVisible();
      await page.goto('/system/admin/settings-definitions');
      await expect(page.getByRole('heading', { name: 'Setting definitions' })).toBeVisible();
      await expect(menu.getByRole('link', { name: 'Setting definitions' })).toHaveAttribute('aria-current', 'page');
      await menu.getByRole('link', { name: 'Back to your work' }).click();
      await expect(page).toHaveURL(new RegExp(`${escape(orgPath)}/for-you$`));
    } finally {
      await sammy.context.close().catch(() => undefined);
    }
  });
});