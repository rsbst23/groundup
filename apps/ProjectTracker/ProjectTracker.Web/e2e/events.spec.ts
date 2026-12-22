import { expect, test, type Page } from '@playwright/test';
import { createProject, openArea, openBrowser, organizationPath, signUpWithOrganization, type Person } from './support/app';
import { newUser, runId } from './support/users';

/**
 * TESTING.md Part 18: events (GU-125). Dana assigns issues to herself; each change's event shows on the Events page,
 * and the assignment notice answers it in the Mailbox. With delivery paused the event waits and the notice comes on
 * Resume; with the notice made to fail twice, the event shows the failed attempts, then is delivered with one notice.
 * The API delivers in the background (about every second), so the checks poll.
 */
test.describe.serial('Part 18: events', () => {
  const organization = `E2E Events ${runId}`;
  let dana: Person;
  let orgPath: string;
  let projectPath: string;
  let key: string;
  // The dev mailbox keeps notices for the API's lifetime, across runs: each title is this run's own
  const first = `First ${runId}`;
  const paused = `While paused ${runId}`;
  const failing = `Fails twice ${runId}`;

  test.beforeAll(async ({ browser }) => {
    dana = await openBrowser(browser, newUser('Dana'));
  });

  test.afterAll(async () => {
    // Never leave the shared dev API paused for the next spec
    await dana?.page.request.post('/api/dev/events/resume', { headers: await csrf(dana.page) }).catch(() => undefined);
    await dana?.context.close().catch(() => undefined);
  });

  async function csrf(page: Page): Promise<Record<string, string>> {
    const { token } = (await (await page.request.get('/auth/csrf')).json()) as { token: string };
    return { 'X-CSRF-Token': token };
  }

  const events = (page: Page) => page.getByRole('region', { name: 'Events' });
  const eventRow = (page: Page, record: string) => events(page).getByRole('row', { name: new RegExp(`Issue created ${record} `) });

  async function createAssignedIssue(page: Page, title: string) {
    await page.goto(`${projectPath}/issues`);
    await page.getByRole('main').getByRole('button', { name: 'Create issue' }).click();
    const dialog = page.getByRole('dialog', { name: 'Create issue' });
    await dialog.getByLabel('Title').fill(title);
    await dialog.getByLabel('Assignee').fill('Dan');
    await page.getByRole('option', { name: /^Dana/ }).click();
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();
    await expect(page).toHaveURL(/selectedIssue=/);
  }

  async function notices(page: Page): Promise<string[]> {
    const response = await page.request.get('/api/dev/notices');
    return ((await response.json()) as { data: { subject: string }[] }).data.map((n) => n.subject);
  }

  test('18.1 An issue change is an event; the notice answers it', async () => {
    const { page } = dana;
    await signUpWithOrganization(dana, organization);
    orgPath = await organizationPath(page, organization);
    projectPath = await createProject(page, organization, `Events ${runId}`);
    key = projectPath.split('/').pop()!;

    await createAssignedIssue(page, first);
    await openArea(page, 'Events');
    await expect(page).toHaveURL(new RegExp(`${orgPath}/admin/events`));
    await expect(eventRow(page, `${key}-1`)).toContainText('Delivered', { timeout: 15_000 });
    // GU-39: who, by the name stored with the event
    await expect(eventRow(page, `${key}-1`)).toContainText('Dana');

    await eventRow(page, `${key}-1`).click();
    const detail = page.getByRole('region', { name: 'Event' });
    await expect(detail.getByRole('row', { name: /IssueAssignedNotice/ })).toContainText('Delivered');
    await expect(detail.getByLabel('Event content')).toContainText(`"title": "${first}"`);

    await page.goto('/mailbox');
    await expect(page.getByRole('table', { name: 'Notices' })).toContainText(`${key}-1 was assigned to you: ${first}`);
  });

  test('18.2 Paused, the change is saved and its event waits; on Resume it is delivered once', async () => {
    const { page } = dana;
    await page.goto(`${orgPath}/admin/events`);
    const dev = page.getByRole('region', { name: 'Dev tools' });
    await dev.getByRole('button', { name: 'Pause delivery' }).click();
    await expect(dev.getByText('Delivery is paused')).toBeVisible();

    await createAssignedIssue(page, paused);
    await page.goto(`${orgPath}/admin/events`);
    await expect(eventRow(page, `${key}-2`)).toContainText('Waiting');
    expect((await notices(page)).filter((s) => s.endsWith(paused))).toEqual([]);

    await dev.getByRole('button', { name: 'Resume delivery' }).click();
    await expect(eventRow(page, `${key}-2`)).toContainText('Delivered', { timeout: 15_000 });
    await expect.poll(async () => (await notices(page)).filter((s) => s.endsWith(paused))).toHaveLength(1);
  });

  test('18.3 A listener made to fail twice is retried, then delivers once', async () => {
    test.setTimeout(90_000);
    const { page } = dana;
    await page.goto(`${orgPath}/admin/events`);
    const dev = page.getByRole('region', { name: 'Dev tools' });
    // Audit's listeners are listed too; pick the notice
    await dev.getByLabel('Listener').click();
    await page.getByRole('option', { name: /IssueAssignedNotice/ }).click();
    await expect(dev.getByLabel('Listener')).toContainText('IssueAssignedNotice');
    await dev.getByLabel('Fail the next').fill('2');
    await dev.getByRole('button', { name: 'Make it fail' }).click();
    await expect(dev.getByLabel('Listener')).toContainText('fails next 2');

    await createAssignedIssue(page, failing);
    await page.goto(`${orgPath}/admin/events`);
    // The retries wait 5 then 10 seconds (±20%)
    await expect(eventRow(page, `${key}-3`)).toContainText('Delivered', { timeout: 45_000 });
    await eventRow(page, `${key}-3`).click();
    const listener = page.getByRole('region', { name: 'Event' }).getByRole('row', { name: /IssueAssignedNotice/ });
    await expect(listener).toContainText('Delivered');
    await expect(listener).toContainText('Failed on purpose (Dev tools)');
    expect((await notices(page)).filter((s) => s.endsWith(failing))).toHaveLength(1);
  });
});
