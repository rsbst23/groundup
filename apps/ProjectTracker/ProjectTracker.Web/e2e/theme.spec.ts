import { expect, test, type Page } from '@playwright/test';
import { openBrowser, signIn } from './support/app';
import { sam } from './support/users';

/**
 * The theme (GU-164): Light, Dark or System from the account menu, kept in this browser, applied before the app
 * loads (the start-up script in index.html), and System following the operating system. Each test has its own
 * browser context, so its local storage starts empty (System).
 */

/** The page backgrounds of the two schemes (src/theme/tokens.ts). */
const LIGHT_PAGE = 'rgb(255, 255, 255)';
const DARK_PAGE = 'rgb(16, 16, 18)';

async function chooseTheme(page: Page, label: 'Light' | 'Dark' | 'System'): Promise<void> {
  await page.getByRole('banner').getByRole('button', { name: 'Account', exact: true }).click();
  const menu = page.getByRole('menu', { name: 'Account', exact: true });
  await menu.getByRole('menuitemradio', { name: label }).click();
  await expect(menu).toBeHidden();
}

async function expectScheme(page: Page, scheme: 'light' | 'dark'): Promise<void> {
  const other = scheme === 'dark' ? 'light' : 'dark';
  await expect(page.locator('html')).toHaveAttribute(`data-${scheme}`, '');
  await expect(page.locator('html')).not.toHaveAttribute(`data-${other}`);
  await expect.poll(() => page.evaluate(() => getComputedStyle(document.body).backgroundColor)).toBe(scheme === 'dark' ? DARK_PAGE : LIGHT_PAGE);
}

test.describe('Theme', () => {
  test('Dark is kept after a reload, and applied before the app loads', async ({ browser }) => {
    const person = await openBrowser(browser, sam);
    const { page } = person;
    await signIn(person);
    await chooseTheme(page, 'Dark');
    await expectScheme(page, 'dark');
    const profile = page.getByRole('banner').getByRole('button', { name: 'Account', exact: true });
    await profile.click();
    await expect(page.getByRole('menuitemradio', { name: 'Dark' })).toHaveAttribute('aria-checked', 'true');
    await page.keyboard.press('Escape');

    await page.reload();
    await expectScheme(page, 'dark');

    // Without the app's code, only index.html's start-up script can have marked the page
    await page.route('**/src/main.tsx*', (route) => route.abort());
    await page.reload({ waitUntil: 'domcontentloaded' });
    await expect(page.locator('html')).toHaveAttribute('data-dark', '');
    await person.context.close();
  });

  test('System follows the operating system', async ({ browser }) => {
    const person = await openBrowser(browser, sam);
    const { page } = person;
    await signIn(person);
    await chooseTheme(page, 'System');
    await page.emulateMedia({ colorScheme: 'dark' });
    await expectScheme(page, 'dark');
    await page.emulateMedia({ colorScheme: 'light' });
    await expectScheme(page, 'light');
    await person.context.close();
  });

  test('Light is kept after a reload, even on a dark operating system', async ({ browser }) => {
    const person = await openBrowser(browser, sam);
    const { page } = person;
    await signIn(person);
    await page.emulateMedia({ colorScheme: 'dark' });
    await chooseTheme(page, 'Light');
    await expectScheme(page, 'light');
    await page.reload();
    await expectScheme(page, 'light');
    await person.context.close();
  });
});
