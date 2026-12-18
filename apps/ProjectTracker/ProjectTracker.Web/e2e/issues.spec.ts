import { expect, test, type Page } from '@playwright/test';
import {
  createProject,
  createRole,
  inviteAndAccept,
  openArea,
  openBrowser,
  organizationPath,
  pickOption,
  scopePath,
  signUpWithOrganization,
  type Person,
} from './support/app';
import { newUser, runId } from './support/users';

/**
 * TESTING.md Part 14: issues (GU-92). Dana founds an organization with a project, creates issues from the list and
 * from the top bar, works in the section beside the list and on the issue's own page, meets a field error, and
 * changes the project's key. Erin, a plain member, reads the issues of a Limited project and changes those of an
 * Open one, but may not delete them. Every run uses new people and names (the run's id).
 */
test.describe.serial('Part 14: issues', () => {
  const organization = `E2E Issues ${runId}`;
  const projectName = `Web Store ${runId}`;
  // A key of the letter W and the run's digits: 2 to 10 characters, a letter first
  const newKey = `W${runId.slice(-8)}`;
  let dana: Person;
  let erin: Person;
  let orgPath: string;
  let projectPath: string;
  let key: string;

  test.beforeAll(async ({ browser }) => {
    dana = await openBrowser(browser, newUser('Dana'));
    erin = await openBrowser(browser, newUser('Erin'));
  });

  test.afterAll(async () => {
    await dana?.context.close().catch(() => undefined);
    await erin?.context.close().catch(() => undefined);
  });

  const title = (page: Page) => page.getByRole('textbox', { name: 'Title', exact: true });
  const section = (page: Page, issue: string) => page.getByRole('region', { name: `Issue ${issue}` });
  const keys = async (page: Page) =>
    (await page.getByRole('region', { name: 'Issues' }).getByRole('row').allInnerTexts()).slice(1).map((row) => row.split(/\s/)[0]);

  test('14.1 Dana creates an issue from the list; it opens beside the list', async () => {
    const { page } = dana;
    await signUpWithOrganization(dana, organization);
    orgPath = await organizationPath(page, organization);
    projectPath = await createProject(page, organization, projectName);
    key = projectPath.split('/').pop()!;
    await expect(page.getByRole('region', { name: 'Issues' }).getByText('No issues yet.')).toBeVisible();

    await page.getByRole('main').getByRole('button', { name: 'Create issue' }).click();
    const dialog = page.getByRole('dialog', { name: 'Create issue' });
    await expect(dialog.getByLabel('Project')).toContainText(projectName);
    await dialog.getByLabel('Title').fill('Login fails on Safari');
    await pickOption(page, dialog, 'Type', 'Bug');
    await pickOption(page, dialog, 'Priority', 'High');
    // The project's members, searched by name: Dana created the project
    await dialog.getByLabel('Assignee').fill('Dan');
    await page.getByRole('option', { name: /^Dana/ }).click();
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();

    await expect(page).toHaveURL(new RegExp(`/projects/${key}/issues\\?selectedIssue=${key}-1$`));
    const row = page.getByRole('region', { name: 'Issues' }).getByRole('row', { name: new RegExp(`^${key}-1 `) });
    await expect(row).toContainText('Bug');
    await expect(row).toContainText('High');
    await expect(row).toContainText('Dana');
    await expect(title(page)).toHaveValue('Login fails on Safari');
    await expect(section(page, `${key}-1`).getByText(/^Created by Dana/)).toBeVisible();
    // Beside the list, not over it: both are on the page
    await expect(page.getByRole('region', { name: 'Issues' })).toBeVisible();
  });

  test('14.2 The section: Save and Cancel, close, Back', async () => {
    const { page } = dana;
    const issue = section(page, `${key}-1`);
    const save = issue.getByRole('button', { name: 'Save', exact: true });
    const cancel = issue.getByRole('button', { name: 'Cancel' });
    await expect(save).toBeDisabled();
    await pickOption(page, issue, 'Status', 'In Progress');
    await expect(save).toBeEnabled();
    await cancel.click();
    await expect(issue.getByLabel('Status')).toHaveText('To Do');
    await expect(save).toBeDisabled();

    await pickOption(page, issue, 'Status', 'In Progress');
    await save.click();
    await expect(page.getByRole('region', { name: 'Issues' }).getByRole('row', { name: new RegExp(`^${key}-1 `) })).toContainText('In Progress');
    await expect(issue.getByText(/Updated \d/)).toBeVisible();

    await issue.getByRole('button', { name: 'Close the issue' }).click();
    await expect(page).toHaveURL(new RegExp(`/projects/${key}/issues$`));
    await expect(title(page)).toHaveCount(0);
    await page.goBack();
    await expect(page).toHaveURL(new RegExp(`selectedIssue=${key}-1$`));
    await expect(title(page)).toHaveValue('Login fails on Safari');
  });

  test('14.3 A field error shows under its field', async () => {
    const { page } = dana;
    const issue = section(page, `${key}-1`);
    await issue.getByLabel('Story points').fill('2000');
    await issue.getByLabel('Estimate (hours)').fill('1.25');
    await issue.getByRole('button', { name: 'Save', exact: true }).click();
    await expect(issue.getByText(/must be between 0 and 1000/)).toBeVisible();
    await expect(issue.getByText('At most one decimal place.')).toBeVisible();
    await issue.getByRole('button', { name: 'Cancel' }).click();
    await expect(issue.getByLabel('Story points')).toHaveValue('');
  });

  test('14.4 From the top bar; search, filter and sort', async () => {
    const { page } = dana;
    await page.goto(`${orgPath}/for-you`);
    await page.getByRole('banner').getByRole('button', { name: 'Create' }).click();
    const dialog = page.getByRole('dialog', { name: 'Create issue' });
    // Outside a project: the one opened last
    await expect(dialog.getByLabel('Project')).toContainText(projectName);
    await dialog.getByLabel('Title').fill('Checkout button misaligned');
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`/projects/${key}/issues\\?selectedIssue=${key}-2$`));
    await expect(title(page)).toHaveValue('Checkout button misaligned');

    const search = page.getByLabel('Search title or key');
    await search.fill(`${key}-1`);
    await expect.poll(() => keys(page)).toEqual([`${key}-1`]);
    await search.fill('checkout');
    await expect.poll(() => keys(page)).toEqual([`${key}-2`]);
    await search.fill('');
    await expect.poll(() => keys(page)).toEqual([`${key}-2`, `${key}-1`]);
    await pickOption(page, page.getByRole('region', { name: 'Issues' }), 'Status', 'In Progress');
    await expect.poll(() => keys(page)).toEqual([`${key}-1`]);
    await pickOption(page, page.getByRole('region', { name: 'Issues' }), 'Status', 'All');
    await page.getByRole('button', { name: 'Key', exact: true }).click();
    await expect.poll(() => keys(page)).toEqual([`${key}-1`, `${key}-2`]);
  });

  test('14.5 The issue on its own page', async () => {
    const { page } = dana;
    await page.getByRole('link', { name: 'Open in full page' }).click();
    await expect(page).toHaveURL(new RegExp(`${orgPath}/browse/${key}-2$`));
    await expect(scopePath(page)).toContainText(projectName);
    await expect(title(page)).toHaveValue('Checkout button misaligned');

    await page.goto(`${orgPath}/browse/${key.toLowerCase()}-2`);
    await expect(page).toHaveURL(new RegExp(`/browse/${key}-2$`));
    await page.goto(`${orgPath}/browse/${key}-99`);
    await expect(page.getByText(`${key}-99 does not exist, or you cannot open it.`)).toBeVisible();
    await page.goto(`${orgPath}/browse/nonsense`);
    await expect(page.getByText('This page does not exist, or you cannot open it')).toBeVisible();

    await page.goto(`${orgPath}/browse/${key}-2`);
    await page.getByRole('link', { name: `All issues of ${projectName}` }).click();
    await expect(page).toHaveURL(new RegExp(`/projects/${key}/issues$`));
  });

  test('14.6 A new project key: old issue addresses still open, numbers go on', async () => {
    const { page } = dana;
    await openArea(page, 'Details');
    const details = page.getByRole('form', { name: 'Details' });
    await details.getByLabel('Key', { exact: true }).fill(newKey);
    await details.getByRole('button', { name: 'Save details' }).click();
    await expect(page).toHaveURL(new RegExp(`/projects/${newKey}/admin/project$`));

    await page.goto(`${orgPath}/browse/${key}-1`);
    await expect(page).toHaveURL(new RegExp(`/browse/${newKey}-1$`));
    await expect(title(page)).toHaveValue('Login fails on Safari');

    await page.goto(`${orgPath}/projects/${newKey}/issues`);
    await expect.poll(() => keys(page)).toEqual([`${newKey}-2`, `${newKey}-1`]);
    await page.getByRole('main').getByRole('button', { name: 'Create issue' }).click();
    const dialog = page.getByRole('dialog', { name: 'Create issue' });
    await dialog.getByLabel('Title').fill('Third');
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`selectedIssue=${newKey}-3$`));
    key = newKey;
    projectPath = `${orgPath}/projects/${newKey}`;
  });

  test('14.7 Erin reads a Limited project’s issues; in an Open one she changes them but cannot delete', async () => {
    const { page } = dana;
    // The organization's roles, not the project's
    await page.goto(`${orgPath}/for-you`);
    await openArea(page, 'Roles');
    await createRole(page, 'Member', `People in ${organization}`);
    await inviteAndAccept(dana, erin, 'Member');

    await page.goto(`${projectPath}/admin/project`);
    const access = page.getByRole('region', { name: 'Access' });
    await pickOption(page, access, 'Who can open the project', 'Limited');
    await access.getByRole('button', { name: 'Save access' }).click();
    await expect(access.getByRole('button', { name: 'Save access' })).toBeDisabled();

    const erinPage = erin.page;
    await erinPage.goto(`${projectPath}/issues?selectedIssue=${key}-1`);
    await expect(erinPage.getByRole('main').getByRole('button', { name: 'Create issue' })).toBeDisabled();
    await expect(erinPage.getByText(/You can read this issue\. Needs the permission projects\.issues\.update/)).toBeVisible();
    await expect(title(erinPage)).toBeDisabled();
    await expect(erinPage.getByRole('button', { name: 'Delete issue…' })).toBeDisabled();
    await erinPage.getByRole('banner').getByRole('button', { name: 'Create' }).click();
    const dialog = erinPage.getByRole('dialog', { name: 'Create issue' });
    await expect(dialog.getByText('Needs the permission projects.issues.create in this project.')).toBeVisible();
    await expect(dialog.getByRole('button', { name: 'Create', exact: true })).toBeDisabled();
    await dialog.getByRole('button', { name: 'Cancel' }).click();

    await pickOption(page, access, 'Who can open the project', 'Open');
    await access.getByRole('button', { name: 'Save access' }).click();
    await expect(access.getByRole('button', { name: 'Save access' })).toBeDisabled();

    await erinPage.reload();
    const issue = section(erinPage, `${key}-1`);
    await pickOption(erinPage, issue, 'Priority', 'Lowest');
    await issue.getByRole('button', { name: 'Save', exact: true }).click();
    await expect(erinPage.getByRole('region', { name: 'Issues' }).getByRole('row', { name: new RegExp(`^${key}-1 `) })).toContainText('Lowest');
    await expect(erinPage.getByRole('button', { name: 'Delete issue…' })).toBeDisabled();
    // Only the project's members can be assigned: Erin opens it through its access level, she is not one
    const searched = erinPage.waitForResponse((r) => r.url().includes('/people') && r.url().includes('searchTerm=Eri'));
    await issue.getByLabel('Assignee').fill('Eri');
    const people = ((await (await searched).json()) as { data: { items: { displayName: string }[] } }).data.items;
    expect(people).toEqual([]);
    await expect(erinPage.getByRole('option', { name: /^Erin/ })).toHaveCount(0);
  });

  test('14.8 Dana deletes an issue; its number is not given again', async () => {
    const { page } = dana;
    await page.goto(`${projectPath}/issues?selectedIssue=${key}-3`);
    await page.getByRole('button', { name: 'Delete issue…' }).click();
    const confirm = page.getByRole('dialog', { name: `Delete ${key}-3?` });
    await confirm.getByRole('button', { name: 'Delete', exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`/projects/${key}/issues$`));
    await expect.poll(() => keys(page)).toEqual([`${key}-2`, `${key}-1`]);
    await page.goto(`${orgPath}/browse/${key}-3`);
    await expect(page.getByText(`${key}-3 does not exist, or you cannot open it.`)).toBeVisible();

    await page.goto(`${projectPath}/issues`);
    await page.getByRole('main').getByRole('button', { name: 'Create issue' }).click();
    const dialog = page.getByRole('dialog', { name: 'Create issue' });
    await dialog.getByLabel('Title').fill('Fourth');
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`selectedIssue=${key}-4$`));
  });
});
