import { expect, test } from '@playwright/test';
import { landed, openBrowser, openArea } from './support/app';
import { signInOnKeycloak } from './support/keycloak';
import { ensureKeycloakUser } from './support/keycloakAdmin';
import { newUser, runId } from './support/users';

/**
 * Create your organization and Profile and sessions (GU-167, PR 3), as Jira's Create your site: a new person lands on
 * /welcome and creates the organization there; someone in organizations already sees them listed first; Profile and
 * sessions keeps the profile, the organizations and the sign-out buttons.
 */
test.describe('Create your organization (GU-167)', () => {
  const person = newUser('Welcome');
  const organization = `Welcome Org ${runId}`;

  test('A new person lands on Create your organization and creates it', async ({ browser }) => {
    await ensureKeycloakUser(person);
    const { page, context } = await openBrowser(browser, person);
    try {
      await page.goto('/');
      await signInOnKeycloak(page, person);
      await landed(page);
      await expect(page).toHaveURL(/\/welcome$/);
      await expect(page.getByRole('heading', { name: 'Create your organization' })).toBeVisible();
      // A small page of its own, with nothing listed yet
      await expect(page.getByRole('banner')).toHaveCount(0);
      await expect(page.getByRole('list', { name: 'Your organizations' })).toHaveCount(0);
      await expect(page.getByText(`Ask your administrator to invite ${person.email}.`)).toBeVisible();

      const name = page.getByLabel('Name', { exact: true });
      await name.fill(organization);
      await expect(page.getByText(`Its address: /welcome-org-${runId}`)).toBeVisible();
      await page.getByRole('button', { name: 'Create organization', exact: true }).click();
      await expect(page).toHaveURL(/\/for-you$/);
      await expect(page.getByRole('banner').getByRole('button', { name: new RegExp(`^Organization: ${organization}`) })).toBeVisible();
    } finally {
      await context.close();
    }
  });

  test('Someone in an organization sees it listed first, and Profile and sessions has no create form', async ({ browser }) => {
    const { page, context } = await openBrowser(browser, person);
    try {
      await page.goto('/welcome');
      await signInOnKeycloak(page, person);
      await expect(page).toHaveURL(/\/welcome$/);
      const listed = page.getByRole('list', { name: 'Your organizations' }).getByRole('link', { name: organization });
      await expect(listed).toBeVisible();
      await listed.click();
      await expect(page).toHaveURL(/\/for-you$/);

      await openArea(page, 'Session');
      await expect(page.getByRole('heading', { name: 'Your organizations' })).toBeVisible();
      await expect(page.getByRole('button', { name: 'Sign out of this app' })).toBeVisible();
      await expect(page.getByRole('heading', { name: 'Create an organization' })).toHaveCount(0);
      await expect(page.getByRole('main').getByRole('button', { name: 'Create', exact: true })).toHaveCount(0);
    } finally {
      await context.close();
    }
  });
});
