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
    // The Status column's filter (GU-92B): ticks apply at once, a chip shows them. A click, not check(): the box follows
    // the address, so it changes a moment after the click
    const issues = page.getByRole('region', { name: 'Issues' });
    await issues.getByRole('button', { name: 'Filter Status' }).click();
    await page.getByRole('dialog', { name: 'Filter Status' }).getByLabel('In Progress').click();
    await expect(page.getByRole('dialog', { name: 'Filter Status' }).getByLabel('In Progress')).toBeChecked();
    // The open panel hides the rest of the page from screen readers (and from getByRole); close it to read the list
    await page.keyboard.press('Escape');
    await expect.poll(() => keys(page)).toEqual([`${key}-1`]);
    await expect(issues.getByText('Status: In Progress')).toBeVisible();
    await issues.getByRole('button', { name: 'Clear filters' }).click();
    await expect(issues.getByText('Status: In Progress')).toHaveCount(0);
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

  test('14.9 Column filters: each kind, chips, a copied link and the page size', async () => {
    const { page } = dana;
    const issues = page.getByRole('region', { name: 'Issues' });
    const filter = async (label: string) => {
      await issues.getByRole('button', { name: `Filter ${label}` }).click();
      return page.getByRole('dialog', { name: `Filter ${label}` });
    };
    // The open panel hides the rest of the page from getByRole, so each check closes it first
    const close = () => page.keyboard.press('Escape');
    // The second issue gets a due date and a flag
    await page.goto(`${projectPath}/issues?selectedIssue=${key}-2`);
    const second = section(page, `${key}-2`);
    await second.getByLabel('Due date').fill('2027-01-15');
    await second.getByLabel('Flagged').check();
    await second.getByRole('button', { name: 'Save', exact: true }).click();
    await expect(issues.getByRole('row', { name: new RegExp(`^${key}-2 `) }).getByLabel('Flagged')).toBeVisible();
    await second.getByRole('button', { name: 'Close the issue' }).click();
    await expect.poll(() => keys(page)).toEqual([`${key}-4`, `${key}-2`, `${key}-1`]);

    // A member: Unassigned, then Me too
    let panel = await filter('Assignee');
    await panel.getByLabel('Unassigned').click();
    await expect(panel.getByLabel('Unassigned')).toBeChecked();
    await close();
    await expect.poll(() => keys(page)).toEqual([`${key}-4`, `${key}-2`]);
    panel = await filter('Assignee');
    await panel.getByLabel('Me', { exact: true }).click();
    await expect(panel.getByLabel('Me', { exact: true })).toBeChecked();
    await close();
    await expect.poll(() => keys(page)).toEqual([`${key}-4`, `${key}-2`, `${key}-1`]);
    await expect(issues.getByText('Assignee: Unassigned, Me')).toBeVisible();
    await expect(page).toHaveURL(/assignee=none(,|%2C)me/);
    await issues.getByRole('button', { name: 'Clear filters' }).click();

    // On/off, and a copied link opens the same view
    panel = await filter('Flagged');
    await panel.getByLabel('Flagged', { exact: true }).click();
    await expect(panel.getByLabel('Flagged', { exact: true })).toBeChecked();
    await close();
    await expect.poll(() => keys(page)).toEqual([`${key}-2`]);
    const copied = await dana.context.newPage();
    await copied.goto(page.url());
    await expect(copied.getByRole('region', { name: 'Issues' }).getByText('Flagged: Flagged')).toBeVisible();
    await expect.poll(() => keys(copied)).toEqual([`${key}-2`]);
    await copied.close();
    await issues.getByText('Flagged: Flagged').locator('..').getByTestId('CancelIcon').click();
    await expect.poll(() => keys(page)).toEqual([`${key}-4`, `${key}-2`, `${key}-1`]);

    // A range of days, with the browser's date picker
    panel = await filter('Due');
    await panel.getByLabel('From').fill('2027-01-01');
    await panel.getByLabel('To (included)').fill('2027-01-31');
    await expect(panel.getByLabel('To (included)')).toHaveValue('2027-01-31');
    await close();
    await expect.poll(() => keys(page)).toEqual([`${key}-2`]);
    await expect(issues.getByText(/^Due: /)).toBeVisible();
    await issues.getByRole('button', { name: 'Clear filters' }).click();

    // Contains, and several values
    panel = await filter('Title');
    await panel.getByLabel('Contains').fill('Four');
    // Applied after the typing pause, then the panel can close
    await expect(page).toHaveURL(/title=Four/);
    await close();
    await expect.poll(() => keys(page)).toEqual([`${key}-4`]);
    await issues.getByRole('button', { name: 'Clear filters' }).click();
    panel = await filter('Type');
    await panel.getByLabel('Bug').click();
    await expect(panel.getByLabel('Bug')).toBeChecked();
    await close();
    await expect.poll(() => keys(page)).toEqual([`${key}-1`]);
    await issues.getByRole('button', { name: 'Clear filters' }).click();
    await expect(issues.getByRole('button', { name: 'Clear filters' })).toHaveCount(0);

    // The page size, and a link that asks for more than the API returns
    await issues.getByRole('combobox', { name: /Rows per page/ }).click();
    await page.getByRole('option', { name: '50', exact: true }).click();
    await expect(page).toHaveURL(/pageSize=50/);
    await page.goto(`${projectPath}/issues?pageSize=500`);
    await expect(issues.getByText('At most 100 per page.')).toBeVisible();

    // A phone's width: the funnels and the chips still fit
    await page.setViewportSize({ width: 390, height: 800 });
    await page.goto(`${projectPath}/issues?status=1`);
    await expect(issues.getByText('Status: In Progress')).toBeVisible();
    await expect(issues.getByRole('button', { name: 'Filter Status' })).toBeVisible();
    await page.setViewportSize({ width: 1280, height: 720 });
  });

  test('14.10 For you: Dana’s issues of both projects, the Project filter, a row opens the issue; not on Erin’s', async () => {
    const { page } = dana;
    // A second project, with one issue assigned to Dana
    await page.goto(`${orgPath}/for-you`);
    const mobileName = `Mobile App ${runId}`;
    const mobilePath = await createProject(page, organization, mobileName);
    const mobileKey = mobilePath.split('/').pop()!;
    await page.getByRole('main').getByRole('button', { name: 'Create issue' }).click();
    const dialog = page.getByRole('dialog', { name: 'Create issue' });
    await dialog.getByLabel('Title').fill('Crash on start');
    await dialog.getByLabel('Assignee').fill('Dan');
    await page.getByRole('option', { name: /^Dana/ }).click();
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`selectedIssue=${mobileKey}-1$`));

    // Newest update first: the new issue, then the first project's issue 1 (the only other one assigned to Dana)
    await page.goto(`${orgPath}/for-you`);
    const mine = page.getByRole('region', { name: 'Assigned to me' });
    const myKeys = async () => (await mine.getByRole('row').allInnerTexts()).slice(1).map((row) => row.split(/\s/)[0]);
    await expect.poll(myKeys).toEqual([`${mobileKey}-1`, `${key}-1`]);
    await expect(mine.getByRole('row', { name: new RegExp(`^${mobileKey}-1 `) })).toContainText(mobileName);
    await expect(mine.getByRole('row', { name: new RegExp(`^${key}-1 `) })).toContainText(projectName);
    await expect(mine.getByRole('button', { name: 'Filter Assignee' })).toHaveCount(0);

    // The Project column's filter: the name contains the text
    await mine.getByRole('button', { name: 'Filter Project' }).click();
    await page.getByRole('dialog', { name: 'Filter Project' }).getByLabel('Contains').fill('Mobile');
    await expect(page).toHaveURL(/project=Mobile/);
    await page.keyboard.press('Escape');
    await expect.poll(myKeys).toEqual([`${mobileKey}-1`]);
    await mine.getByRole('button', { name: 'Clear filters' }).click();
    await expect.poll(myKeys).toEqual([`${mobileKey}-1`, `${key}-1`]);

    // A row opens the issue's own page
    await mine.getByRole('row', { name: new RegExp(`^${key}-1 `) }).click();
    await expect(page).toHaveURL(new RegExp(`${orgPath}/browse/${key}-1$`));
    await expect(title(page)).toHaveValue('Login fails on Safari');

    // Erin opens the first project (Open) but nothing is assigned to her
    await erin.page.goto(`${orgPath}/for-you`);
    await expect(erin.page.getByRole('region', { name: 'Assigned to me' }).getByText('No issues are assigned to you.')).toBeVisible();
  });
});
