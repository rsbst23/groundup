import { expect, test } from '@playwright/test';
import { landed, openBrowser, organizationPath, signUpWithOrganization } from './support/app';
import { signInOnKeycloak } from './support/keycloak';
import { newUser, runId } from './support/users';

/**
 * Signed out and the sign-in page (GU-167, PR 2), as Jira's: a page that needs a session goes straight to Keycloak and
 * back to it; a sign-out says "You are signed out." and stays; a refused sign-in shows why and does not start another;
 * Keycloak's sign-in and Register pages are in Project Tracker's look. (An enterprise organization's own address
 * going straight to its company sign-in is in enterprise.spec.ts, 16B.7.)
 */

/** Keycloak's address in the dev stack. */
const KEYCLOAK = /localhost:8080\/realms\//;

test.describe('Signed out (GU-167)', () => {
  const founder = newUser('Signin');
  const organization = `Sign In Org ${runId}`;

  test('A page that needs a session goes straight to Keycloak, then back to that page', async ({ browser }) => {
    const first = await openBrowser(browser, founder);
    let projects: string;
    try {
      await signUpWithOrganization(first, organization);
      projects = `${await organizationPath(first.page, organization)}/projects`;
    } finally {
      await first.context.close();
    }

    const person = await openBrowser(browser, founder);
    try {
      const { page } = person;
      await page.goto(projects);
      // No page of ours on the way: Keycloak's sign-in at once
      await page.waitForURL(KEYCLOAK);
      await signInOnKeycloak(page, founder);
      await landed(page);
      expect(new URL(page.url()).pathname).toBe(projects);
      await expect(page.getByRole('heading', { name: `Projects in ${organization}` })).toBeVisible();
    } finally {
      await person.context.close();
    }
  });

  test('A sign-out says You are signed out. and stays there', async ({ browser }) => {
    const person = await openBrowser(browser, founder);
    try {
      const { page } = person;
      await page.goto('/');
      await signInOnKeycloak(page, founder);
      await landed(page);
      await page.getByRole('banner').getByRole('button', { name: 'Account', exact: true }).click();
      await page.getByRole('menuitem', { name: /^Sign out/ }).click();

      await expect(page.getByRole('heading', { name: 'You are signed out.' })).toBeVisible();
      await expect(page).toHaveURL(/\/sign-in$/);
      // It does not go to Keycloak by itself
      await page.waitForTimeout(1500);
      await expect(page).toHaveURL(/\/sign-in$/);
      const main = page.getByRole('main');
      await expect(main.getByRole('button', { name: 'Sign in', exact: true })).toBeVisible();
      await expect(main.getByRole('button', { name: 'Sign in with a different account' })).toBeVisible();
      await expect(main.getByRole('button', { name: 'Sign in and ask for my password' })).toBeVisible();
      // A small page of its own: no top bar, no sidebar
      await expect(page.getByRole('banner')).toHaveCount(0);

      // Opening the site again later goes to Keycloak, as Jira does
      await page.goto('/');
      await page.waitForURL(KEYCLOAK);
    } finally {
      await person.context.close();
    }
  });

  test('A refused sign-in shows why and does not start another', async ({ browser }) => {
    const person = await openBrowser(browser, founder);
    try {
      const { page } = person;
      await page.goto('/sign-in?error=FLOW_EXPIRED&next=%2Fsession');
      await expect(page.getByText('The sign-in did not complete: FLOW_EXPIRED')).toBeVisible();
      await expect(page.getByText('The sign-in took too long (over 30 minutes). Start again.')).toBeVisible();
      const main = page.getByRole('main');
      await expect(main.getByRole('button', { name: 'Sign in', exact: true })).toBeVisible();
      await expect(main.getByRole('button', { name: 'Try a different account' })).toBeVisible();
      // The outcome leaves the address; the page stays
      await expect(page).toHaveURL(/\/sign-in\?next=%2Fsession$/);
      await page.waitForTimeout(1500);
      expect(page.url()).not.toMatch(KEYCLOAK);

      // Sign in from there comes back to the page asked for
      await main.getByRole('button', { name: 'Sign in', exact: true }).click();
      await signInOnKeycloak(page, founder);
      await landed(page);
      await expect(page).toHaveURL(/\/session$/);
    } finally {
      await person.context.close();
    }
  });

  test("Keycloak's sign-in and Register pages are in Project Tracker's look", async ({ browser }) => {
    const person = await openBrowser(browser, founder);
    try {
      const { page } = person;
      await page.goto('/');
      await page.waitForURL(KEYCLOAK);
      await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible();
      await expect.poll(() => page.evaluate(() => getComputedStyle(document.body).fontFamily)).toMatch(/Inter/);

      await page.getByRole('link', { name: 'Create an account' }).click();
      await expect(page.getByRole('heading', { name: 'Create an account' })).toBeVisible();
      await expect(page.locator('#password-confirm')).toBeVisible();
      await expect(page.getByRole('link', { name: /back to sign in/i })).toBeVisible();
    } finally {
      await person.context.close();
    }
  });
});
