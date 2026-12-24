import { expect, test } from '@playwright/test';
import { createProject, createRole, escape, goHome, inviteAndAccept, openArea, openBrowser, openSearch, organizationPath, searchControl, searchPanel, signIn, signUpWithOrganization, type Person } from './support/app';
import { newUser, runId, sam } from './support/users';

/**
 * Quick search (GU-169, `.kiro/specs/ui-modernization/gu-169-quick-search/`): the top bar's search, opened by a click,
 * `/` or Ctrl K, with recent projects before typing, projects and pages after, the keyboard, and only what the person
 * may open. Issues and the Search results page are PR 3's part of this file.
 */
test.describe.serial('Quick search', () => {
  const organization = `Search ${runId}`;
  const project = `Checkout ${runId}`;
  let admin: Person;
  let member: Person;
  let orgPath = '';
  let projectPath = '';

  test.beforeAll(async ({ browser }) => {
    admin = await openBrowser(browser, newUser('SearchAdmin'));
    member = await openBrowser(browser, newUser('SearchMember'));
    await signUpWithOrganization(admin, organization);
    orgPath = await organizationPath(admin.page, organization);
    projectPath = await createProject(admin.page, organization, project);
  });

  test.afterAll(async () => {
    await admin?.context.close();
    await member?.context.close();
  });

  test('Opens by a click, / and Ctrl K; Escape closes it and the focus goes back', async () => {
    const { page } = admin;
    await page.goto(`${orgPath}/for-you`);
    await expect(searchControl(page)).toBeVisible();

    const panel = await openSearch(page);
    await page.keyboard.press('Escape');
    await expect(panel).toBeHidden();
    await expect(searchControl(page)).toBeFocused();

    await page.getByRole('main').click();
    await page.keyboard.press('/');
    await expect(searchPanel(page).getByRole('combobox', { name: 'Search' })).toBeFocused();
    // The slash opened it and was not typed
    await expect(searchPanel(page).getByRole('combobox', { name: 'Search' })).toHaveValue('');
    await page.keyboard.press('Escape');
    await expect(panel).toBeHidden();

    await page.getByRole('main').click();
    await page.keyboard.press('Control+k');
    await expect(searchPanel(page).getByRole('combobox', { name: 'Search' })).toBeFocused();
    await page.keyboard.press('Escape');
    await expect(panel).toBeHidden();
  });

  test('A / typed in a field is typed; Ctrl K from a field opens search', async () => {
    const { page } = admin;
    await page.goto(`${orgPath}/projects`);
    const field = page.getByRole('main').getByLabel('Search');
    await field.click();
    await page.keyboard.press('/');
    await expect(field).toHaveValue('/');
    await expect(searchPanel(page)).toHaveCount(0);

    await page.keyboard.press('Control+k');
    await expect(searchPanel(page).getByRole('combobox', { name: 'Search' })).toBeFocused();
    await page.keyboard.press('Escape');
    await expect(searchPanel(page)).toBeHidden();
  });

  test('A / does nothing while another dialog is open', async () => {
    const { page } = admin;
    await page.goto(`${projectPath}/issues`);
    await page.getByRole('banner').getByRole('button', { name: 'Create', exact: true }).click();
    const create = page.getByRole('dialog', { name: 'Create issue' });
    await expect(create).toBeVisible();
    // The focus is on the dialog's panel, not in a field; the slash must still not open search
    await create.getByRole('heading').click();
    await page.keyboard.press('/');
    await expect(searchPanel(page)).toHaveCount(0);
    await page.keyboard.press('Escape');
    await expect(create).toBeHidden();
  });

  test('Before typing: the recent projects and the common pages', async () => {
    const { page } = admin;
    await page.goto(`${projectPath}/issues`);
    await goHome(page);
    const panel = await openSearch(page);
    await expect(panel.getByRole('group', { name: 'Recent' }).getByRole('option', { name: new RegExp(project) })).toBeVisible();
    await expect(panel.getByRole('group', { name: 'Pages' }).getByRole('option')).toHaveText([/For you/, /Projects/]);
    await page.keyboard.press('Escape');
  });

  test('Finds a project by name and by key, a page, and opens each', async () => {
    const { page } = admin;
    await page.goto(`${orgPath}/for-you`);
    const key = projectPath.split('/').pop()!;

    let panel = await openSearch(page);
    await panel.getByRole('combobox', { name: 'Search' }).fill(project.toLowerCase());
    await expect(panel.getByRole('group', { name: 'Projects' }).getByRole('option', { name: new RegExp(project) })).toBeVisible();
    await panel.getByRole('group', { name: 'Projects' }).getByRole('option', { name: new RegExp(project) }).click();
    await expect(page).toHaveURL(new RegExp(`${escape(projectPath)}/issues$`));
    await expect(panel).toBeHidden();

    panel = await openSearch(page);
    await panel.getByRole('combobox', { name: 'Search' }).fill(key.toLowerCase());
    await expect(panel.getByRole('group', { name: 'Projects' }).getByRole('option', { name: new RegExp(project) })).toBeVisible();
    await page.keyboard.press('Escape');

    panel = await openSearch(page);
    await panel.getByRole('combobox', { name: 'Search' }).fill('invitations');
    const invitations = panel.getByRole('group', { name: 'Pages' }).getByRole('option', { name: /Invitations/ });
    await expect(invitations).toBeVisible();
    await invitations.click();
    await expect(page).toHaveURL(new RegExp(`${escape(orgPath)}/admin/invitations$`));
  });

  test('The arrow keys move through the rows and wrap; Enter opens the highlighted one', async () => {
    const { page } = admin;
    await page.goto(`${orgPath}/for-you`);
    const panel = await openSearch(page);
    const input = panel.getByRole('combobox', { name: 'Search' });
    await input.fill('organization');
    const options = panel.getByRole('option');
    await expect(options).toHaveCount(5);
    // Pages show at once; Enter waits until the text is searched (the progress bar is gone), as a person's would
    await expect(panel.getByRole('progressbar')).toHaveCount(0);
    // The first row is highlighted when the results appear
    await expect(options.nth(0)).toHaveAttribute('aria-selected', 'true');
    await expect(input).toHaveAttribute('aria-activedescendant', (await options.nth(0).getAttribute('id'))!);
    await page.keyboard.press('ArrowDown');
    await expect(options.nth(1)).toHaveAttribute('aria-selected', 'true');
    await expect(options.nth(0)).toHaveAttribute('aria-selected', 'false');
    await page.keyboard.press('ArrowUp');
    await page.keyboard.press('ArrowUp');
    await expect(options.nth(4)).toHaveAttribute('aria-selected', 'true');
    await page.keyboard.press('ArrowDown');
    await expect(options.nth(0)).toHaveAttribute('aria-selected', 'true');
    await page.keyboard.press('End');
    await expect(options.nth(4)).toHaveAttribute('aria-selected', 'true');
    await page.keyboard.press('Home');
    await expect(options.nth(0)).toHaveAttribute('aria-selected', 'true');

    await page.keyboard.press('ArrowDown');
    const target = await options.nth(1).getAttribute('href');
    await page.keyboard.press('Enter');
    await expect(panel).toBeHidden();
    await expect(page).toHaveURL(new RegExp(`${escape(target!)}$`));
  });

  test('Only the pages the person may open are found', async () => {
    await goHome(admin.page);
    await openArea(admin.page, 'Roles');
    await createRole(admin.page, 'Member', `People in ${organization}`);
    await inviteAndAccept(admin, member, 'Member');

    // The administrator finds the Audit log; the member, who may not open it, finds nothing
    const adminPanel = await openSearch(admin.page);
    await adminPanel.getByRole('combobox', { name: 'Search' }).fill('audit');
    await expect(adminPanel.getByRole('group', { name: 'Pages' }).getByRole('option', { name: /Audit log/ })).toBeVisible();
    await admin.page.keyboard.press('Escape');

    const memberPanel = await openSearch(member.page);
    await memberPanel.getByRole('combobox', { name: 'Search' }).fill('audit');
    await expect(memberPanel.getByText('No results for "audit"')).toBeVisible();
    await expect(memberPanel.getByRole('option')).toHaveCount(0);
    // What the member may open is found
    await memberPanel.getByRole('combobox', { name: 'Search' }).fill('profile');
    await expect(memberPanel.getByRole('option', { name: /Profile/ })).toBeVisible();
    await member.page.keyboard.press('Escape');
  });

  test('Enter with nothing to open: inside a project, its issues with the text; elsewhere, the Search results page', async () => {
    const { page } = admin;
    await page.goto(`${projectPath}/issues`);
    let panel = await openSearch(page);
    await panel.getByRole('combobox', { name: 'Search' }).fill('zzqx');
    await expect(panel.getByText('No results for "zzqx"')).toBeVisible();
    await page.keyboard.press('Enter');
    await expect(page).toHaveURL(new RegExp(`${escape(projectPath)}/issues\\?q=zzqx$`));
    await expect(panel).toBeHidden();

    await page.goto(`${orgPath}/for-you`);
    panel = await openSearch(page);
    await panel.getByRole('combobox', { name: 'Search' }).fill('zzqx');
    await expect(panel.getByText('No results for "zzqx"')).toBeVisible();
    await page.keyboard.press('Enter');
    await expect(page).toHaveURL(new RegExp(`${escape(orgPath)}/search\\?q=zzqx$`));
    await expect(panel).toBeHidden();
    await expect(page.getByRole('heading', { name: 'Search results' })).toBeVisible();
    await expect(page.getByRole('main').getByLabel('Search title or key')).toHaveValue('zzqx');
  });

  test('The Projects page starts with the text of ?q=', async () => {
    const { page } = admin;
    await page.goto(`${orgPath}/projects?q=check`);
    await expect(page.getByRole('main').getByLabel('Search')).toHaveValue('check');
    await expect(page.getByRole('main').getByRole('link', { name: new RegExp(project) })).toBeVisible();
  });

  test('On a phone, Search is an icon that opens a full screen panel with Close search', async () => {
    const { page } = admin;
    await page.goto(`${orgPath}/for-you`);
    await page.setViewportSize({ width: 390, height: 800 });
    try {
      const panel = await openSearch(page);
      await panel.getByRole('combobox', { name: 'Search' }).fill('check');
      await expect(panel.getByRole('option', { name: new RegExp(project) })).toBeVisible();
      await panel.getByRole('button', { name: 'Close search' }).click();
      await expect(panel).toBeHidden();
    } finally {
      await page.setViewportSize({ width: 1280, height: 720 });
    }
  });

  test('No search on System pages, and the keys do nothing there', async ({ browser }) => {
    const sammy = await openBrowser(browser, sam);
    try {
      const { page } = sammy;
      await signIn(sammy);
      await page.goto('/system/admin/organizations');
      await expect(page.getByRole('navigation', { name: 'System administration' })).toBeVisible();
      await expect(searchControl(page)).toHaveCount(0);
      await page.getByRole('main').click();
      await page.keyboard.press('/');
      await page.keyboard.press('Control+k');
      await expect(searchPanel(page)).toHaveCount(0);
    } finally {
      await sammy.context.close().catch(() => undefined);
    }
  });
});
