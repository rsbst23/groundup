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
  await expect(scopePath(page)).toContainText(organization);
}

/** Signs in from the Session page with the password asked for (an existing account). */
export async function signIn(person: Person): Promise<void> {
  const { page } = person;
  await ensureKeycloakUser(person.user);
  await page.goto('/session');
  await page.getByRole('button', { name: 'Sign in and ask for my password' }).click();
  await signInOnKeycloak(page, person.user);
  await expect(page.getByRole('banner').getByRole('button', { name: 'Sign out' })).toBeVisible();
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

/** Picks an option of an MUI select by its label. */
export async function pickOption(page: Page, scope: Locator, label: string, option: string): Promise<void> {
  await scope.getByLabel(label).click();
  await page.getByRole('option', { name: option, exact: true }).click();
}

export function escape(text: string): string {
  return text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}
