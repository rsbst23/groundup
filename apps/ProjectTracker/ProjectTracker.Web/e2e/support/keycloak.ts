import { expect, type Page } from '@playwright/test';
import type { TestUser } from './users';

/** Keycloak's address in the dev stack. */
const KEYCLOAK = /localhost:8080/;

/**
 * On a Keycloak page (its login or registration form): signs in as `user`, whose account exists
 * already (ensureKeycloakUser), and returns once the browser is back on the app. From the
 * registration form it goes to the login form first: the tests never register through Keycloak's
 * form, because that sends a verification email.
 */
export async function signInOnKeycloak(page: Page, user: TestUser): Promise<void> {
  await page.waitForURL(KEYCLOAK);
  if (await page.locator('#password-confirm').isVisible()) {
    // "Back to sign in" in Project Tracker's login theme (GU-167), "Back to Login" in Keycloak's own
    await page.getByRole('link', { name: /back to (login|sign in)/i }).click();
  }
  await page.locator('#username').fill(user.email);
  await page.locator('#password').fill(user.password);
  await page.locator('input[type=submit], button[type=submit]').first().click();
  const formError = page.locator('[id^="input-error"], .kc-feedback-text').first();
  await expect
    .poll(
      async () => {
        if (!KEYCLOAK.test(page.url())) return 'app';
        if (await formError.isVisible().catch(() => false)) return `error: ${await formError.innerText()}`;
        return 'waiting';
      },
      { timeout: 30_000, intervals: [500] },
    )
    .toBe('app');
}
