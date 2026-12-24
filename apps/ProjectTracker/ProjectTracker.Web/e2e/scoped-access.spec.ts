import { execFileSync } from 'node:child_process';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { expect, test } from '@playwright/test';
import {
  createRole,
  createProject,
  enterScope,
  escape,
  goHome,
  inviteAndAccept,
  openArea,
  openBrowser,
  organizationPath,
  pickOption,
  expectWhere,
  searchAndEnterScope,
  signIn,
  signUpWithOrganization,
  type Person,
} from './support/app';
import { newUser, runId, sam } from './support/users';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..', '..', '..', '..');

/**
 * TESTING.md Part 7: scoped access (GU-105), on the addresses and shell of GU-117. One story, in
 * order: Alice founds an organization, creates roles, a project and a child organization, brings Bob
 * in and gives him a role in the project; Sam manages the System members. Every run uses new people
 * and names (the run's id).
 */
test.describe.serial('Part 7: scoped access', () => {
  const organization = `E2E Org ${runId}`;
  const project = `Case A ${runId}`;
  const childOrganization = `E2E Child ${runId}`;
  let alice: Person;
  let bob: Person;
  let orgPath = '';

  test.beforeAll(async ({ browser }) => {
    alice = await openBrowser(browser, newUser('Alice'));
    bob = await openBrowser(browser, newUser('Bob'));
  });

  test.afterAll(async () => {
    // Closing can trip over Playwright's own trace files for these long-lived contexts (ENOENT);
    // the steps have finished by then, so that is not a failure of the part
    await alice?.context.close().catch(() => undefined);
    await bob?.context.close().catch(() => undefined);
  });

  test('7.1 Alice founds an organization; the top bar shows where she is', async () => {
    await signUpWithOrganization(alice, organization);
    const { page } = alice;
    orgPath = await organizationPath(page, organization);
    await expect(page).toHaveURL(new RegExp(`${escape(orgPath)}/for-you$`));
    await expectWhere(page, { organization, project: null });
    // The gear: Personal settings and her organization's settings, and no System administration (she is not a System Admin)
    await page.getByRole('banner').getByRole('button', { name: 'Settings', exact: true }).click();
    const gear = page.getByRole('menu', { name: 'Settings', exact: true });
    await expect(gear.getByRole('menuitem')).toHaveText(['Personal settings', 'Organization settings']);
    await page.keyboard.press('Escape');
  });

  test('7.2 Roles: Defined in and For; a role for each project', async () => {
    const { page } = alice;
    await openArea(page, 'Roles');
    // The address names the organization by its slug (GU-117)
    await expect(page).toHaveURL(new RegExp(`${escape(orgPath)}/admin/roles$`));
    await expect(page.getByRole('heading', { name: `Roles at ${organization}` })).toBeVisible();
    const tenantAdmin = page.getByRole('row', { name: /Tenant Admin/ });
    await expect(tenantAdmin).toContainText('Built-in');
    await expect(tenantAdmin).toContainText('System');
    await expect(page.getByRole('columnheader', { name: /Type/ })).toHaveCount(0);

    await createRole(page, 'Member', `People in ${organization}`);
    await expect(page.getByText('Defined in here · For: people here')).toBeVisible();
    await openArea(page, 'Roles');
    await createRole(page, 'Case Reviewer', new RegExp(`^People in each project under ${escape(organization)}`));
    await expect(page.getByText('Defined in here · For: each project')).toBeVisible();

    await openArea(page, 'Roles');
    await expect(page.getByRole('row', { name: /Case Reviewer/ })).toContainText('Each project');
    await expect(page.getByRole('row', { name: /^Member/ })).toContainText('People here');
  });

  test('7.3 Bob joins the organization by invitation', async () => {
    await inviteAndAccept(alice, bob, 'Member');
    await expectWhere(bob.page, { organization });
  });

  test('7.4 Alice creates a project and becomes its Admin', async () => {
    const { page } = alice;
    const projectPath = await createProject(page, organization, project);
    await expectWhere(page, { organization, project });
    expect(projectPath).toMatch(new RegExp(`^${escape(orgPath)}/projects/[A-Z][A-Z0-9]+$`));

    await openArea(page, 'Members');
    await expect(page.getByRole('heading', { name: `Members of ${project}` })).toBeVisible();
    await expect(page.getByText(/does not inherit roles/)).toBeVisible();
    await expect(page.getByRole('row', { name: /Alice E2E/ })).toContainText('Project Admin');
  });

  test("7.5 Roles at the project: the organization's role for each project, read-only", async () => {
    const { page } = alice;
    await openArea(page, 'Roles');
    const reviewer = page.getByRole('row', { name: /Case Reviewer/ });
    await expect(reviewer).toContainText(organization);
    await expect(reviewer.getByRole('button', { name: 'Delete' })).toBeDisabled();
    // Member is given in the organization, not in its projects
    await expect(page.getByRole('row', { name: /^Member/ })).toHaveCount(0);
  });

  test('7.6 Bulk add: Bob, from the organization, with a role', async () => {
    const { page } = alice;
    await openArea(page, 'Members');
    await page.getByRole('button', { name: 'Add members' }).click();
    const dialog = page.getByRole('dialog', { name: `Add members to ${project}` });
    const bobRow = dialog.getByRole('listitem').filter({ hasText: bob.user.email });
    await expect(bobRow).toContainText(organization);
    await bobRow.getByRole('button').click();
    await pickOption(page, dialog, 'Give them a role (optional)', 'Case Reviewer');
    await dialog.getByRole('button', { name: 'Add 1 person' }).click();
    await expect(dialog).toBeHidden();
    await expect(page.getByRole('row', { name: /Bob E2E/ })).toContainText('Case Reviewer');
  });

  test('7.7 The details panel: take a role away and give it back', async () => {
    const { page } = alice;
    await page.getByRole('row', { name: /Bob E2E/ }).click();
    const panel = page.getByLabel('Details of Bob E2E');
    await expect(panel).toBeVisible();
    await panel.locator('.MuiChip-root', { hasText: 'Case Reviewer' }).locator('.MuiChip-deleteIcon').click();
    await expect(panel.getByText('No roles in')).toBeVisible();
    await panel.getByRole('button', { name: 'Add role' }).click();
    await page.getByRole('menuitem', { name: /Case Reviewer/ }).click();
    await expect(panel.locator('.MuiChip-root', { hasText: 'Case Reviewer' })).toBeVisible();
    await panel.getByRole('button', { name: 'Close the details' }).click();
    await expect(panel).toBeHidden();
  });

  test('7.8 Bob enters the project; his organization role does not count there', async () => {
    const { page } = bob;
    await goHome(page);
    await enterScope(page, project);
    // Project actions has no Project settings: he may not change the project (GU-165 D11, GU-166)
    await page.getByRole('main').getByRole('button', { name: 'Project actions' }).click();
    const actions = page.getByRole('menu', { name: 'Project actions' });
    await expect(actions.getByRole('menuitem', { name: /^Delete project/ })).toBeVisible();
    await expect(actions.getByRole('menuitem', { name: 'Project settings' })).toHaveCount(0);
    await page.keyboard.press('Escape');
    // Its address says why
    await page.goto(new URL(page.url()).pathname.replace(/\/issues$/, '/admin/members'));
    await expect(page.getByText('Permission needed')).toBeVisible();
    await expect(page.getByText(`do not count in ${project}`)).toBeVisible();
  });

  test('7.9 A child organization: Alice opens its address; roles above count there', async () => {
    const output = execFileSync(
      'powershell',
      ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', join(repoRoot, 'scripts', 'dev-add-child-org.ps1'), '-Parent', organization, '-Name', childOrganization],
      { stdio: 'pipe', encoding: 'utf8' },
    );
    const childSlug = /Slug: (\S+)/.exec(output)?.[1];
    expect(childSlug, "the child organization's slug").toBeDefined();
    const { page } = alice;
    // A child organization has its own slug; she is not a member there, so she opens it by its address
    await page.goto(`/${childSlug}/for-you`);
    await expectWhere(page, { organization: childOrganization, project: null });

    // Tenant inherits roles: Alice, Tenant Admin of the parent, may read here and sees its roles
    await openArea(page, 'Roles');
    await expect(page.getByRole('row', { name: /^Member/ })).toContainText(organization);
    await openArea(page, 'Members');
    await expect(page.getByRole('heading', { name: `Members of ${childOrganization}` })).toBeVisible();
  });

  test("7.10 The sidebar's project search finds the project by name", async () => {
    const { page } = alice;
    await page.goto(`${orgPath}/for-you`);
    await searchAndEnterScope(page, project);
    await expect(page).toHaveURL(new RegExp(`${escape(orgPath)}/projects/[A-Z][A-Z0-9]+/issues$`));
  });

  test('7.11 Sam manages the System members; the last System Admin stays', async ({ browser }) => {
    const samPerson = await openBrowser(browser, sam);
    try {
      const { page } = samPerson;
      await signIn(samPerson);
      await openArea(page, 'System members');
      await expect(page.getByRole('heading', { name: 'System members' })).toBeVisible();
      await expect(page).toHaveURL(/\/system\/admin\/members$/);
      const samRow = page.getByRole('row', { name: new RegExp(escape(sam.email)) });
      await expect(samRow).toContainText('System Admin');

      await samRow.getByRole('button', { name: 'Remove' }).click();
      await page.getByRole('dialog', { name: 'Remove System member' }).getByRole('button', { name: 'Remove' }).click();
      await expect(page.getByText(/LAST_SUPERADMIN/)).toBeVisible();

      await page.getByLabel('Email of someone who has signed in').fill(bob.user.email);
      await page.getByRole('button', { name: 'Add', exact: true }).click();
      const bobRow = page.getByRole('row', { name: new RegExp(escape(bob.user.email)) });
      await expect(bobRow).toBeVisible();
      await bobRow.getByRole('button', { name: 'Remove' }).click();
      await page.getByRole('dialog', { name: 'Remove System member' }).getByRole('button', { name: 'Remove' }).click();
      await expect(bobRow).toHaveCount(0);
    } finally {
      await samPerson.context.close();
    }
  });
});
