import { expect, type Browser, type BrowserContext, type Locator, type Page } from '@playwright/test';
import { signInOnKeycloak } from './keycloak';
import { ensureKeycloakUser } from './keycloakAdmin';
import type { TestUser } from './users';

/** A person's own browser (its own cookies), so several people can be signed in at once. */
export interface Person {
  user: TestUser;
  context: BrowserContext;
  page: Page;
}

export async function openBrowser(browser: Browser, user: TestUser): Promise<Person> {
  const context = await browser.newContext();
  return { user, context, page: await context.newPage() };
}

/**
 * A new person founding `organization`; ends signed in, on the organization's For you page. The Keycloak account is
 * created first (verified), the person signs in on Keycloak's form, and creates the organization on Create your
 * organization (/welcome, GU-167), where a person with none lands.
 */
export async function signUpWithOrganization(person: Person, organization: string): Promise<void> {
  const { page } = person;
  await ensureKeycloakUser(person.user);
  await page.goto('/sign-in');
  await page.getByRole('button', { name: 'Sign in and ask for my password' }).click();
  await signInOnKeycloak(page, person.user);
  await landed(page);
  // Someone in other organizations already is asked to choose one: the new organization is chosen below instead
  const picker = page.getByRole('dialog', { name: 'Choose an organization' });
  const welcome = page.getByRole('heading', { name: 'Create your organization' });
  await expect(page.getByRole('banner').getByRole('button', { name: 'Account', exact: true }).or(picker).or(welcome).first()).toBeVisible();
  if (await picker.isVisible()) {
    await picker.getByRole('button', { name: 'Not now' }).click();
    await expect(picker).toBeHidden();
  }
  await page.goto('/welcome');
  await expect(page.getByRole('heading', { name: 'Create your organization' })).toBeVisible();
  await page.getByLabel('Name', { exact: true }).fill(organization);
  // It becomes the session's organization, and the tab opens its For you
  await page.getByRole('button', { name: 'Create organization', exact: true }).click();
  await expect(page).toHaveURL(/\/for-you$/);
  await expectWhere(page, { organization });
  await goHome(page);
  await expectWhere(page, { organization });
}

/** Signs in from the sign-in page with the password asked for (an existing account). */
export async function signIn(person: Person): Promise<void> {
  const { page } = person;
  await ensureKeycloakUser(person.user);
  await page.goto('/sign-in');
  await page.getByRole('button', { name: 'Sign in and ask for my password' }).click();
  await signInOnKeycloak(page, person.user);
  await landed(page);
  // In the app, or on Create your organization for someone with no organization to open (GU-167)
  const welcome = page.getByRole('heading', { name: 'Create your organization' });
  await expect(page.getByRole('banner').getByRole('button', { name: 'Account', exact: true }).or(welcome).first()).toBeVisible();
}

/**
 * Waits for the sign-in page to finish the sign-in's outcome and go on (GU-167): the tab is back in the app, past the
 * sign-in page and the root, so a click right after is not undone by their navigation.
 */
export async function landed(page: Page): Promise<void> {
  await page.waitForURL((url) => {
    const path = url.pathname;
    return !path.startsWith('/realms/') && !path.startsWith('/auth/') && path !== '/sign-in' && path !== '/';
  });
}
/** The root, which opens the session's organization (its For you page, GU-117). */
export async function goHome(page: Page): Promise<void> {
  await page.goto('/');
  await expect(page).not.toHaveURL(/\/$/);
}

/**
 * Where the tab is (GU-117; GU-165): the organization is the top bar's switcher (`Organization: Acme`, or
 * `Organization: System`); the project is the project header's breadcrumb, or on its settings pages the Project settings
 * menu's title (GU-166), where there is no header. Leave a part out to not check it; give
 * `project: null` to check that the tab is in no project.
 */
export async function expectWhere(page: Page, where: { organization?: string; project?: string | null }): Promise<void> {
  if (where.organization !== undefined) {
    await expect(page.getByRole('banner').getByRole('button', { name: new RegExp(`^Organization: ${escape(where.organization)}`) })).toBeVisible();
  }
  const breadcrumb = page.getByRole('main').getByRole('navigation', { name: 'Breadcrumb' });
  const projectSettings = page.getByRole('navigation', { name: 'Project settings' });
  if (where.project === null) {
    await expect(breadcrumb).toHaveCount(0);
    await expect(projectSettings).toHaveCount(0);
  } else if (where.project !== undefined) {
    const named = breadcrumb.locator('[aria-current="page"]', { hasText: where.project }).or(projectSettings.getByText(where.project, { exact: true }));
    await expect(named.first()).toBeVisible();
  }
}

/** The pages of a project's Project settings menu; the others are only in the gear. */
const projectPages = new Set(['Details', 'Areas', 'Members', 'Access', 'Roles', 'Policies', 'Settings']);

/**
 * Opens an administration page (GU-117) through its settings area (GU-166): in a project, Project actions › Project
 * settings, then the page in its menu; otherwise the gear's Organization settings, then the page in its menu. `System members` and `Settings admin` (Setting definitions) are in System administration, from the gear.
 */
export async function openArea(page: Page, label: string): Promise<void> {
  await expect(page.getByRole('banner')).toBeVisible();
  if (label === 'Session') {
    await page.getByRole('banner').getByRole('button', { name: 'Account', exact: true }).click();
    await page.getByRole('menu', { name: 'Account', exact: true }).getByRole('menuitem', { name: 'Profile and sessions', exact: true }).click();
    await expect(page).toHaveURL(/\/session$/);
    return;
  }
  const system: Record<string, string> = { 'System members': '/system/admin/members', 'Settings admin': '/system/admin/settings-definitions' };
  if (system[label]) {
    // System administration (GU-166): from the gear, then the page in its menu
    const systemMenu = page.getByRole('navigation', { name: 'System administration' });
    if ((await systemMenu.count()) === 0) {
      await page.getByRole('banner').getByRole('button', { name: 'Settings', exact: true }).click();
      await page.getByRole('menu', { name: 'Settings', exact: true }).getByRole('menuitem', { name: 'System administration' }).click();
      await expect(systemMenu).toBeVisible();
    }
    await systemMenu.locator(`a[href="${system[label]}"]`).click();
    return;
  }
  // A project's pages (GU-166): from its Project settings menu, opened from Project actions on its other pages
  const projectMenu = page.getByRole('navigation', { name: 'Project settings' });
  const projectActions = page.getByRole('main').getByRole('button', { name: 'Project actions' });
  const organizationMenu = page.getByRole('navigation', { name: 'Organization settings' });
  // The counts below decide where the page is: wait until its left column is there (a page still loading has none)
  await expect(page.getByRole('navigation', { name: 'Work' }).or(projectMenu).or(organizationMenu).first()).toBeVisible();
  if (projectPages.has(label) && (await projectMenu.count()) === 0 && (await projectActions.count()) > 0) {
    await projectActions.click();
    await page.getByRole('menu', { name: 'Project actions' }).getByRole('menuitem', { name: 'Project settings', exact: true }).click();
    await expect(projectMenu).toBeVisible();
  }
  if (projectPages.has(label) && (await projectMenu.count()) > 0) {
    await projectMenu.getByRole('link', { name: label, exact: true }).click();
    return;
  }
  // An organization's pages: from Organization settings, opened from the gear
  if ((await organizationMenu.count()) === 0) {
    await page.getByRole('banner').getByRole('button', { name: 'Settings', exact: true }).click();
    await page.getByRole('menu', { name: 'Settings', exact: true }).getByRole('menuitem', { name: 'Organization settings', exact: true }).click();
    await expect(organizationMenu).toBeVisible();
  }
  await organizationMenu.getByRole('link', { name: label, exact: true }).click();
}

/**
 * Goes to a scope by name (GU-117): a project from the sidebar's Projects, an organization from the
 * top bar's organization switcher (GU-165); then waits for the top bar to show it.
 */
export async function enterScope(page: Page, name: string): Promise<void> {
  const project = page.getByRole('navigation', { name: 'Work' }).getByRole('link', { name: new RegExp(`^${escape(name)}`) });
  // The sidebar loads its projects after the page: give it a moment before trying the organizations
  const isProject = await project
    .first()
    .waitFor({ state: 'visible', timeout: 5000 })
    .then(() => true)
    .catch(() => false);
  if (isProject) {
    await project.first().click();
  } else {
    await page.getByRole('banner').getByRole('button', { name: /^Organization: / }).click();
    await page.getByRole('menu', { name: 'Organizations' }).getByRole('menuitemradio', { name: new RegExp(`^${escape(name)}`) }).click();
  }
  await expectWhere(page, isProject ? { project: name } : { organization: name });
}

/** Finds a project with the Projects page's search and opens it. */
export async function searchAndEnterScope(page: Page, name: string): Promise<void> {
  // The sidebar has no search (GU-165): the Projects page's does it, as Jira's
  await page.getByRole('navigation', { name: 'Work' }).getByRole('link', { name: /^View all/ }).click();
  // Wait for the Projects page: the page before it can still be showing its own search box
  await expect(page.getByRole('heading', { name: /^Projects in / })).toBeVisible();
  await page.getByRole('main').getByLabel('Search', { exact: true }).fill(name);
  await page.getByRole('main').getByRole('list', { name: 'Projects' }).getByRole('link', { name: new RegExp(`^${escape(name)}`) }).click();
  await expectWhere(page, { project: name });
}

/**
 * Creates a project from the organization's Projects page (the sidebar's View all) with the suggested
 * key; ends on it. Returns its address (`/{slug}/projects/{KEY}`); its pages are below it.
 */
export async function createProject(page: Page, organization: string, name: string): Promise<string> {
  const work = page.getByRole('navigation', { name: 'Work' });
  // On a settings page the area's menu has the sidebar's place (GU-166): back to the work first. Wait for one of
  // them, so a page still loading does not count as either
  const back = page.getByRole('link', { name: /^Back to / });
  await expect(work.or(back).first()).toBeVisible();
  if ((await work.count()) === 0) {
    await back.first().click();
    await expect(work).toBeVisible();
  }
  await work.getByRole('link', { name: /^View all/ }).click();
  await expect(page.getByRole('heading', { name: `Projects in ${organization}` })).toBeVisible();
  await page.getByRole('main').getByRole('button', { name: 'Create project' }).click();
  const dialog = page.getByRole('dialog', { name: 'Create project' });
  await dialog.getByLabel('Project name').fill(name);
  // The key is suggested from the name
  await expect(dialog.getByLabel('Key', { exact: true })).not.toHaveValue('');
  await dialog.getByRole('button', { name: 'Create', exact: true }).click();
  await expect(page).toHaveURL(/\/projects\/[A-Z][A-Z0-9]{1,9}\/issues$/);
  await expectWhere(page, { project: name });
  return new URL(page.url()).pathname.replace(/\/issues$/, '');
}

/** An organization's address prefix (`/{slug}`), from the signed-in person's list of organizations. */
/** The top bar's Search control (GU-169): the box, or below 1100px an icon, both named Search. */
export function searchControl(page: Page): Locator {
  return page.getByRole('banner').getByRole('button', { name: 'Search', exact: true });
}

/** Quick search's panel (GU-169). */
export function searchPanel(page: Page): Locator {
  return page.getByRole('dialog', { name: 'Search' });
}

/** Opens quick search from the top bar and returns its panel, with the cursor in its input. */
export async function openSearch(page: Page): Promise<Locator> {
  await searchControl(page).click();
  const panel = searchPanel(page);
  await expect(panel.getByRole('combobox', { name: 'Search' })).toBeFocused();
  return panel;
}

export async function organizationPath(page: Page, name: string): Promise<string> {
  const tenants = (await (await page.request.get('/auth/me/tenants')).json()) as { name: string; slug: string }[];
  const tenant = tenants.find((t) => t.name === name);
  expect(tenant, `organization ${name}`).toBeDefined();
  return `/${tenant!.slug}`;
}

/** The slug the API makes from an organization's name (SlugGenerator), for an organization the person is not a member of. */
export function slugOf(name: string): string {
  return name.toLowerCase().replace(/[^a-z0-9-]+/g, '-').replace(/-{2,}/g, '-').replace(/^-|-$/g, '') || 'org';
}
/** Creates a role from the Roles page; ends on the new role's page. */
export async function createRole(page: Page, name: string, target: string | RegExp): Promise<void> {
  await page.getByRole('button', { name: 'New role' }).click();
  const dialog = page.getByRole('dialog', { name: 'New role' });
  await dialog.getByLabel('Name').fill(name);
  await dialog.getByLabel(target).check();
  await dialog.getByRole('button', { name: 'Create' }).click();
  await expect(page.getByRole('heading', { name, exact: true })).toBeVisible();
}

/**
 * `inviter` invites `invitee` with `role` from the Invitations page; the invitee accepts from the
 * development mailbox's link and signs in on Keycloak (the account is created first, verified).
 */
export async function inviteAndAccept(inviter: Person, invitee: Person, role: string): Promise<void> {
  const { page } = inviter;
  await openArea(page, 'Invitations');
  const links = await sendInvitations(page, [invitee.user.email], role);

  // The link the page showed is the emailed one (the dev API keeps invitation emails instead of sending them)
  const emails = (await (await page.request.get('/api/dev/invitation-emails')).json()) as {
    data: { to: string; acceptUrl: string }[];
  };
  const invitation = emails.data.find((e) => e.to === invitee.user.email);
  expect(invitation, 'the invitation email').toBeDefined();
  expect(links[invitee.user.email]).toBe(invitation!.acceptUrl);

  await ensureKeycloakUser(invitee.user);
  await invitee.page.goto(links[invitee.user.email]!);
  await invitee.page.getByRole('button', { name: 'Accept invitation' }).click();
  await signInOnKeycloak(invitee.page, invitee.user);
  await expect(invitee.page.getByText(/You joined/)).toBeVisible();
  // The organization the invitation joined is the session's default now
  await goHome(invitee.page);
}

/**
 * From the Invitations page: invites `emails` with `role` in one go, checks each was invited in the result table, and
 * closes the dialog. Returns each email's link as the table showed it (GU-69 part 3: shown once, to copy).
 */
export async function sendInvitations(page: Page, emails: string[], role: string): Promise<Record<string, string>> {
  await page.getByRole('button', { name: 'Invite', exact: true }).click();
  const dialog = page.getByRole('dialog', { name: 'Invite people' });
  await dialog.getByLabel('Emails').fill(emails.join('\n'));
  await pickOption(page, dialog, 'Role', role);
  await dialog.getByRole('button', { name: emails.length > 1 ? `Send ${emails.length} invitations` : 'Send invitation' }).click();
  const results = dialog.getByRole('table', { name: 'Invitation results' });
  const links: Record<string, string> = {};
  for (const email of emails) {
    await expect(results.getByRole('row').filter({ hasText: email })).toContainText('Invited');
    links[email] = await dialog.getByLabel(`Link for ${email}`).inputValue();
  }
  await dialog.getByRole('button', { name: 'Done' }).click();
  await expect(dialog).toBeHidden();
  return links;
}

/** Picks an option of an MUI select by its label. */
export async function pickOption(page: Page, scope: Locator, label: string, option: string): Promise<void> {
  await scope.getByLabel(label).click();
  await page.getByRole('option', { name: option, exact: true }).click();
}

export function escape(text: string): string {
  return text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

/** Creates a policy on the Policies page with the given permissions, allowed, and saves it. */
export async function createPolicy(page: Page, name: string, keys: string[]): Promise<void> {
  await page.getByRole('button', { name: 'New policy' }).click();
  const dialog = page.getByRole('dialog', { name: 'New policy' });
  await dialog.getByLabel('Name').fill(name);
  await dialog.getByRole('button', { name: 'Create and choose permissions' }).click();
  await expect(page.getByRole('heading', { name, exact: true })).toBeVisible();
  for (const key of keys) {
    await page.getByLabel('Search name, key or description').fill(key);
    const row = page.getByRole('row').filter({ has: page.getByRole('cell', { name: key, exact: true }) });
    await row.getByRole('button', { name: 'Add ›' }).click();
    // The permission is on both sides now; the left side says it is in the policy
    await expect(row.filter({ hasText: 'In policy' })).toHaveCount(1);
  }
  await page.getByRole('button', { name: 'Save', exact: true }).click();
  const bar = page.getByRole('alert').filter({ hasText: 'allowed' });
  await expect(bar).toContainText(`${keys.length} allowed · 0 denied`);
  await expect(bar).not.toContainText('unsaved');
}
