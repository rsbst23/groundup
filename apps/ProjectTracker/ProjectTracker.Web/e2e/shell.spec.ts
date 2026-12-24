import { expect, test } from '@playwright/test';
import { openBrowser, signUpWithOrganization } from './support/app';
import { newUser, runId } from './support/users';

/**
 * The app shell (GU-165, `.kiro/specs/ui-modernization/gu-165-shell/`): the organization switcher, the account menu
 * and the developer panel (PR 1); the sidebar and the project header (PR 2).
 */

test.describe('Shell: the top bar', () => {
  test('The switcher lists the organizations, marks the current one, and offers Create an organization', async ({ browser }) => {
    const person = await openBrowser(browser, newUser('ShellSwitch'));
    const { page } = person;
    const organization = `Shell Switch ${runId}`;
    await signUpWithOrganization(person, organization);
    const switcher = page.getByRole('banner').getByRole('button', { name: `Organization: ${organization}` });
    await expect(switcher).toBeVisible();
    await switcher.click();
    const menu = page.getByRole('menu', { name: 'Organizations' });
    await expect(menu.getByRole('menuitemradio', { name: organization })).toHaveAttribute('aria-checked', 'true');
    await menu.getByRole('menuitem', { name: 'Create an organization' }).click();
    await expect(page).toHaveURL(/\/session$/);
    await person.context.close();
  });

  test('The account menu has Profile and sessions, Theme and Sign out, and no organization switching', async ({ browser }) => {
    const person = await openBrowser(browser, newUser('ShellAccount'));
    const { page } = person;
    await signUpWithOrganization(person, `Shell Account ${runId}`);
    await page.getByRole('banner').getByRole('button', { name: 'Account', exact: true }).click();
    const menu = page.getByRole('menu', { name: 'Account', exact: true });
    await expect(menu.getByRole('menuitem', { name: 'Profile and sessions' })).toBeVisible();
    await expect(menu.getByRole('menuitemradio', { name: 'System' })).toBeVisible();
    await expect(menu.getByRole('menuitem', { name: /^Sign out/ })).toBeVisible();
    await expect(menu.getByText('Switch organization')).toHaveCount(0);
    await person.context.close();
  });

  test('The developer panel shows the requests and opens the development pages', async ({ browser }) => {
    const person = await openBrowser(browser, newUser('ShellTools'));
    const { page } = person;
    // In an organization, so the gear has its Organization section
    await signUpWithOrganization(person, `Shell Tools ${runId}`);
    // The gear has no Developer section any more
    await page.getByRole('banner').getByRole('button', { name: 'Administration' }).click();
    await expect(page.getByRole('menu', { name: 'Administration' }).getByText('Developer')).toHaveCount(0);
    await page.keyboard.press('Escape');
    await page.getByRole('banner').getByRole('button', { name: 'Developer tools' }).click();
    const panel = page.getByRole('dialog', { name: 'Developer tools' });
    await expect(panel.getByRole('tab', { name: 'Requests', selected: true })).toBeVisible();
    // The page's own calls were recorded
    await expect(panel.getByRole('table', { name: 'Requests' }).getByRole('row', { name: /\/auth\/me/ }).first()).toBeVisible();
    await panel.getByRole('tab', { name: 'Mailbox' }).click();
    await expect(page).toHaveURL(/\/mailbox$/);
    await expect(panel).toBeHidden();
    await person.context.close();
  });
});
