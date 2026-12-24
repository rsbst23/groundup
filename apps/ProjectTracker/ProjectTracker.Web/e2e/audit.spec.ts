import { expect, test, type Page } from '@playwright/test';
import { createProject, openArea, openBrowser, organizationPath, pickOption, signUpWithOrganization, type Person } from './support/app';
import { newUser, runId } from './support/users';

/**
 * TESTING.md Part 19: the audit log (GU-39). Dana changes an issue and its History says so a moment later; with
 * delivery paused the line waits for Resume; a project's key change is in the Audit log with its sentence. The API
 * delivers events in the background (about every second), so the checks poll.
 */
test.describe.serial('Part 19: audit', () => {
  const organization = `E2E Audit ${runId}`;
  const newKey = `A${runId.slice(-8)}`;
  let dana: Person;
  let orgPath: string;
  let projectPath: string;
  let key: string;

  test.beforeAll(async ({ browser }) => {
    dana = await openBrowser(browser, newUser('Dana'));
  });

  test.afterAll(async () => {
    // Never leave the shared dev API paused for the next spec
    const page = dana?.page;
    if (page) {
      const { token } = (await (await page.request.get('/auth/csrf')).json()) as { token: string };
      await page.request.post('/api/dev/events/resume', { headers: { 'X-CSRF-Token': token } }).catch(() => undefined);
    }
    await dana?.context.close().catch(() => undefined);
  });

  const section = (page: Page) => page.getByRole('region', { name: `Issue ${key}-1` });
  const history = (page: Page) => section(page).getByRole('region', { name: 'History' });

  test('19.1 History: the creation, then each change in words', async () => {
    const { page } = dana;
    await signUpWithOrganization(dana, organization);
    orgPath = await organizationPath(page, organization);
    projectPath = await createProject(page, organization, `Audit ${runId}`);
    key = projectPath.split('/').pop()!;
    await page.getByRole('main').getByRole('button', { name: 'Create issue' }).click();
    const dialog = page.getByRole('dialog', { name: 'Create issue' });
    await dialog.getByLabel('Title').fill('Audited');
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`selectedIssue=${key}-1$`));
    await expect(history(page)).toContainText('created the issue', { timeout: 15_000 });

    await pickOption(page, section(page), 'Priority', 'High');
    await section(page).getByRole('button', { name: 'Save', exact: true }).click();

    await expect(history(page)).toContainText('changed Priority from Medium to High', { timeout: 15_000 });
    await expect(history(page).getByRole('listitem').first()).toContainText(/Dana/);
  });

  test('19.2 Paused delivery: the line waits, and arrives on Resume', async () => {
    const { page } = dana;
    await page.goto(`${orgPath}/admin/events`);
    const dev = page.getByRole('region', { name: 'Dev tools' });
    await dev.getByRole('button', { name: 'Pause delivery' }).click();
    await expect(dev.getByText('Delivery is paused')).toBeVisible();

    await page.goto(`${projectPath}/issues?selectedIssue=${key}-1`);
    await pickOption(page, section(page), 'Status', 'In Progress');
    // Leaving the page cancels a save still on its way: wait for its answer (the field shows the choice before it)
    const saved = page.waitForResponse((response) => response.request().method() === 'PUT' && new URL(response.url()).pathname === `/api/issues/${key}-1`);
    await section(page).getByRole('button', { name: 'Save', exact: true }).click();
    expect((await saved).ok()).toBe(true);
    await expect(section(page).getByLabel('Status')).toHaveText('In Progress');
    // Saved, but its event waits: the History has no line for it
    await page.goto(`${orgPath}/admin/events`);
    await expect(page.getByRole('region', { name: 'Events' }).getByRole('row', { name: new RegExp(`Issue updated ${key}-1 `) }).first()).toContainText('Waiting');
    await page.goto(`${projectPath}/issues?selectedIssue=${key}-1`);
    await expect(history(page)).toContainText('changed Priority from Medium to High');
    await expect(history(page)).not.toContainText('Status from');

    await page.goto(`${orgPath}/admin/events`);
    await page.getByRole('region', { name: 'Dev tools' }).getByRole('button', { name: 'Resume delivery' }).click();
    await expect(page.getByRole('region', { name: 'Dev tools' }).getByText('Delivery is paused')).toBeHidden();
    // The issue's History loads once, so open it after the event is delivered (the list shows it on a reload)
    const event = page.getByRole('region', { name: 'Events' }).getByRole('row', { name: new RegExp(`Issue updated ${key}-1 `) }).first();
    await expect(async () => {
      await page.reload();
      await expect(event).toContainText('Delivered', { timeout: 2_000 });
    }).toPass({ timeout: 30_000 });
    await page.goto(`${projectPath}/issues?selectedIssue=${key}-1`);
    await expect(history(page)).toContainText('changed Status from To Do to In Progress');
  });

  test('19.3 The Audit log: a project key change, with its sentence', async () => {
    const { page } = dana;
    await page.goto(`${projectPath}/admin/project`);
    const details = page.getByRole('form', { name: 'Details' });
    await details.getByLabel('Key', { exact: true }).fill(newKey);
    await details.getByRole('button', { name: 'Save details' }).click();
    await expect(page).toHaveURL(new RegExp(`/projects/${newKey}/admin/project$`));

    await page.goto(`${orgPath}/for-you`);
    await openArea(page, 'Audit log');
    await expect(page).toHaveURL(new RegExp(`${orgPath}/admin/audit`));
    const log = page.getByRole('region', { name: 'Audit log' });
    await log.getByRole('button', { name: 'Filter Action' }).click();
    await page.getByRole('dialog', { name: 'Filter Action' }).getByLabel('Contains').fill('key-changed');
    await expect(page).toHaveURL(/action=key-changed/);
    await page.keyboard.press('Escape');
    const row = log.getByRole('row', { name: new RegExp(`changed the project key from ${key} to ${newKey}`) });
    await expect(row).toBeVisible({ timeout: 15_000 });
    await expect(row).toContainText('Dana');

    await row.click();
    await expect(page.getByRole('region', { name: 'Audit entry' }).getByLabel('Values')).toContainText(`"newKey": "${newKey}"`);
  });
});
