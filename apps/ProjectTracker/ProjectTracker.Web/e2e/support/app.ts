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
 * Signs up on the Session page, founding `organization`; ends signed in, on the organization's For
 * you page. The Keycloak account is created first (verified), and the person signs in on Keycloak's
 * login form.
 */
export async function signUpWithOrganization(person: Person, organization: string): Promise<void> {
  const { page } = person;
  await ensureKeycloakUser(person.user);
  await page.goto('/session');
  await page.getByLabel('Organization name').fill(organization);
  await page.getByRole('button', { name: 'Sign up and create it' }).click();
  await signInOnKeycloak(page, person.user);
  await landed(page);
  await goHome(page);
  await expectWhere(page, { organization });
}

/** Signs in from the Session page with the password asked for (an existing account). */
export async function signIn(person: Person): Promise<void> {
  const { page } = person;
  await ensureKeycloakUser(person.user);
  await page.goto('/session');
  await page.getByRole('button', { name: 'Sign in and ask for my password' }).click();
  await signInOnKeycloak(page, person.user);
  await landed(page);
  await expect(page.getByRole('banner').getByRole('button', { name: 'Account', exact: true })).toBeVisible();
}

/**
 * Waits for the Session page to finish the sign-in's outcome (it clears the address with its own
 * navigation), so a click right after is not undone by it.
 */
async function landed(page: Page): Promise<void> {
  await expect(page).toHaveURL(/\/session$/);
}

/** The root, which opens the session's organization (its For you page, GU-117). */
export async function goHome(page: Page): Promise<void> {
  await page.goto('/');
  await expect(page).not.toHaveURL(/\/$/);
}

/**
 * Where the tab is (GU-117; GU-165): the organization is the top bar's switcher (`Organization: Acme`, or
 * `Organization: System`); the project is the project header's breadcrumb. Leave a part out to not check it; give
 * `project: null` to check that the tab is in no project.
 */
export async function expectWhere(page: Page, where: { organization?: string; project?: string | null }): Promise<void> {
  if (where.organization !== undefined) {
    await expect(page.getByRole('banner').getByRole('button', { name: new RegExp(`^Organization: ${escape(where.organization)}`) })).toBeVisible();
  }
  const breadcrumb = page.getByRole('main').getByRole('navigation', { name: 'Breadcrumb' });
  if (where.project === null) {
    await expect(breadcrumb).toHaveCount(0);
  } else if (where.project !== undefined) {
    await expect(breadcrumb.locator('[aria-current="page"]')).toContainText(where.project);
  }
}

/** The pages of a project's Project settings menu; the others are only in the gear. */
const projectPages = new Set(['Details', 'Areas', 'Members', 'Access', 'Roles', 'Policies', 'Settings']);

/**
 * Opens an administration page (GU-117): in a project, from its Project actions menu (GU-165); otherwise from
 * the gear's Organization section. `System members` and `Settings admin` are the gear's System pages.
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
    await page.getByRole('button', { name: 'Administration' }).click();
    await page.getByRole('menu', { name: 'Administration' }).locator(`a[href="${system[label]}"]`).click();
    return;
  }
  const projectActions = page.getByRole('main').getByRole('button', { name: 'Project actions' });
  if (projectPages.has(label) && (await projectActions.count()) > 0) {
    await projectActions.click();
    await page.getByRole('menu', { name: 'Project actions' }).getByRole('menuitem', { name: label, exact: true }).click();
    return;
  }
  await page.getByRole('button', { name: 'Administration' }).click();
  // The Organization section comes first
  await page.getByRole('menu', { name: 'Administration' }).getByRole('menuitem', { name: label, exact: true }).first().click();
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
  await page.getByRole('main').getByLabel('Search').fill(name);
  await page.getByRole('main').getByRole('list', { name: 'Projects' }).getByRole('link', { name: new RegExp(`^${escape(name)}`) }).click();
  await expectWhere(page, { project: name });
}

/**
 * Creates a project from the organization's Projects page (the sidebar's View all) with the suggested
 * key; ends on it. Returns its address (`/{slug}/projects/{KEY}`); its pages are below it.
 */
export async function createProject(page: Page, organization: string, name: string): Promise<string> {
  await page.getByRole('navigation', { name: 'Work' }).getByRole('link', { name: /^View all/ }).click();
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
