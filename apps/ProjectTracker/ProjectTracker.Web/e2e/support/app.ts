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
 * Signs up on the Session page, founding `organization`; ends signed in, in that organization. The
 * Keycloak account is created first (verified), and the person signs in on Keycloak's login form.
 */
export async function signUpWithOrganization(person: Person, organization: string): Promise<void> {
  const { page } = person;
  await ensureKeycloakUser(person.user);
  await page.goto('/session');
  await page.getByLabel('Organization name').fill(organization);
  await page.getByRole('button', { name: 'Sign up and create it' }).click();
  await signInOnKeycloak(page, person.user);
  await landed(page);
  await expect(scopePath(page)).toContainText(organization);
}

/** Signs in from the Session page with the password asked for (an existing account). */
export async function signIn(person: Person): Promise<void> {
  const { page } = person;
  await ensureKeycloakUser(person.user);
  await page.goto('/session');
  await page.getByRole('button', { name: 'Sign in and ask for my password' }).click();
  await signInOnKeycloak(page, person.user);
  await landed(page);
  await expect(page.getByRole('banner').getByRole('button', { name: 'Sign out' })).toBeVisible();
}

/**
 * Waits for the Session page to finish the sign-in's outcome (it clears the address with its own
 * navigation), so a click right after is not undone by it.
 */
async function landed(page: Page): Promise<void> {
  await expect(page).toHaveURL(/\/session$/);
}

/** The top bar's path to the current scope (ScopePath). */
export function scopePath(page: Page): Locator {
  return page.getByLabel('Current scope');
}

/** Opens a page from the navigation on the left. */
export async function openArea(page: Page, label: string): Promise<void> {
  await page.getByRole('navigation').getByRole('link', { name: label, exact: true }).click();
}

/** The scope picker dialog, opened from the top bar's CHANGE. */
export async function openScopePicker(page: Page): Promise<Locator> {
  await scopePath(page).getByRole('button', { name: 'Change' }).click();
  const dialog = page.getByRole('dialog', { name: 'Change scope' });
  await expect(dialog).toBeVisible();
  return dialog;
}

/** Goes to a scope by name from the picker (a link, GU-112), and waits for the top bar to show it. */
export async function enterScope(page: Page, name: string): Promise<void> {
  const dialog = await openScopePicker(page);
  await dialog.getByRole('link', { name: new RegExp(`^${escape(name)}`) }).click();
  await expect(dialog).toBeHidden();
  await expect(scopePath(page)).toContainText(name);
}

/** Goes to a scope by searching the picker for its name (any level the person may open). */
export async function searchAndEnterScope(page: Page, name: string): Promise<void> {
  const dialog = await openScopePicker(page);
  await dialog.getByPlaceholder('Search by name').fill(name);
  await dialog.getByRole('link', { name: new RegExp(`^${escape(name)}`) }).click();
  await expect(dialog).toBeHidden();
  await expect(scopePath(page)).toContainText(name);
}

/** Creates a workspace from the picker in the current organization; ends in it. Returns its address. */
export async function createWorkspace(page: Page, organization: string, name: string): Promise<string> {
  const picker = await openScopePicker(page);
  await picker.getByRole('button', { name: 'New workspace' }).click();
  await picker.getByLabel(`New workspace in ${organization}`).fill(name);
  await picker.getByRole('button', { name: 'Create' }).click();
  await expect(picker).toBeHidden();
  await expect(scopePath(page)).toContainText(name);
  await expect(page).toHaveURL(/\/s\/workspace:[0-9a-f-]{36}$/);
  return new URL(page.url()).pathname;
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
  await page.getByRole('button', { name: 'Invite', exact: true }).click();
  const dialog = page.getByRole('dialog', { name: 'Invite someone' });
  await dialog.getByLabel('Email').fill(invitee.user.email);
  await pickOption(page, dialog, 'Role', role);
  await dialog.getByRole('button', { name: 'Send invitation' }).click();
  await expect(dialog).toBeHidden();

  // The dev API keeps invitation emails instead of sending them
  const emails = (await (await page.request.get('/api/dev/invitation-emails')).json()) as {
    data: { to: string; acceptUrl: string }[];
  };
  const invitation = emails.data.find((e) => e.to === invitee.user.email);
  expect(invitation, 'the invitation email').toBeDefined();

  await ensureKeycloakUser(invitee.user);
  await invitee.page.goto(invitation!.acceptUrl);
  await invitee.page.getByRole('button', { name: 'Accept invitation' }).click();
  await signInOnKeycloak(invitee.page, invitee.user);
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
