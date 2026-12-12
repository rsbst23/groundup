import { execFileSync } from 'node:child_process';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { expect, test, type Page } from '@playwright/test';
import {
  enterScope,
  escape,
  openArea,
  openBrowser,
  openScopePicker,
  pickOption,
  scopePath,
  signIn,
  signUpWithOrganization,
  type Person,
} from './support/app';
import { newUser, runId, sam } from './support/users';
import { signInOnKeycloak } from './support/keycloak';
import { ensureKeycloakUser } from './support/keycloakAdmin';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..', '..', '..');

/**
 * TESTING.md Part 7: scoped access (GU-105). One story, in order: Alice founds an organization,
 * creates roles, a workspace and a child organization, brings Bob in and gives him a role in the
 * workspace; Sam manages the System members. Every run uses new people and names (the run's id).
 */
test.describe.serial('Part 7: scoped access', () => {
  const organization = `E2E Org ${runId}`;
  const workspace = `Case A ${runId}`;
  const childOrganization = `E2E Child ${runId}`;
  let alice: Person;
  let bob: Person;

  test.beforeAll(async ({ browser }) => {
    alice = await openBrowser(browser, newUser('Alice'));
    bob = await openBrowser(browser, newUser('Bob'));
  });

  test.afterAll(async () => {
    await alice?.context.close();
    await bob?.context.close();
  });

  test('7.1 Alice founds an organization; the top bar shows where she is', async () => {
    await signUpWithOrganization(alice, organization);

    const picker = await openScopePicker(alice.page);
    await expect(picker.getByText(organization)).toBeVisible();
    await expect(picker.getByText('CURRENT')).toBeVisible();
    // System leads to her organization but she cannot enter it: shown, not clickable
    await expect(picker.getByText('System', { exact: true })).toBeVisible();
    await expect(picker.getByRole('link', { name: /^System/ })).toHaveCount(0);
    await picker.getByRole('button', { name: 'Close', exact: true }).click();
    await expect(scopePath(alice.page)).toContainText(organization);
  });

  test('7.2 Roles: Defined in and For; a role for each workspace', async () => {
    const { page } = alice;
    await openArea(page, 'Roles');
    // Scoped pages carry the scope in the address (GU-112)
    await expect(page).toHaveURL(/\/s\/tenant:[0-9a-f-]{36}\/roles$/);
    await expect(page.getByRole('heading', { name: `Roles at ${organization}` })).toBeVisible();
    const tenantAdmin = page.getByRole('row', { name: /Tenant Admin/ });
    await expect(tenantAdmin).toContainText('Built-in');
    await expect(tenantAdmin).toContainText('System');
    await expect(page.getByRole('columnheader', { name: /Type/ })).toHaveCount(0);

    await createRole(page, 'Member', `People in ${organization}`);
    await expect(page.getByText('Defined in here · For: people here')).toBeVisible();

    await openArea(page, 'Roles');
    await createRole(page, 'Case Reviewer', new RegExp(`^People in each workspace under ${escape(organization)}`));
    await expect(page.getByText('Defined in here · For: each workspace')).toBeVisible();

    await openArea(page, 'Roles');
    await expect(page.getByRole('row', { name: /Case Reviewer/ })).toContainText('Each workspace');
    await expect(page.getByRole('row', { name: /^Member/ })).toContainText('People here');
  });

  test('7.3 Bob joins the organization by invitation', async () => {
    const { page } = alice;
    await openArea(page, 'Invitations');
    await page.getByRole('button', { name: 'Invite', exact: true }).click();
    const dialog = page.getByRole('dialog', { name: 'Invite someone' });
    await dialog.getByLabel('Email').fill(bob.user.email);
    await pickOption(page, dialog, 'Role', 'Member');
    await dialog.getByRole('button', { name: 'Send invitation' }).click();
    await expect(dialog).toBeHidden();

    // The dev API keeps invitation emails instead of sending them
    const emails = (await (await page.request.get('/api/dev/invitation-emails')).json()) as {
      data: { to: string; acceptUrl: string }[];
    };
    const invitation = emails.data.find((e) => e.to === bob.user.email);
    expect(invitation, 'the invitation email').toBeDefined();

    await ensureKeycloakUser(bob.user);
    await bob.page.goto(invitation!.acceptUrl);
    await bob.page.getByRole('button', { name: 'Accept invitation' }).click();
    await signInOnKeycloak(bob.page, bob.user);
    await expect(scopePath(bob.page)).toContainText(organization);
  });

  test('7.4 Alice creates a workspace and becomes its Admin', async () => {
    const { page } = alice;
    const picker = await openScopePicker(page);
    await picker.getByRole('button', { name: 'New workspace' }).click();
    await picker.getByLabel(`New workspace in ${organization}`).fill(workspace);
    await picker.getByRole('button', { name: 'Create' }).click();
    await expect(picker).toBeHidden();
    await expect(scopePath(page)).toContainText(organization);
    await expect(scopePath(page)).toContainText(workspace);
    await expect(page).toHaveURL(/\/s\/workspace:[0-9a-f-]{36}$/);

    await openArea(page, 'Members');
    await expect(page.getByRole('heading', { name: `Members of ${workspace}` })).toBeVisible();
    await expect(page.getByText(/does not inherit roles/)).toBeVisible();
    await expect(page.getByRole('row', { name: /Alice E2E/ })).toContainText('Workspace Admin');
  });

  test("7.5 Roles at the workspace: the organization's role for each workspace, read-only", async () => {
    const { page } = alice;
    await openArea(page, 'Roles');
    const reviewer = page.getByRole('row', { name: /Case Reviewer/ });
    await expect(reviewer).toContainText(organization);
    await expect(reviewer.getByRole('button', { name: 'Delete' })).toBeDisabled();
    // Member is given in the organization, not in its workspaces
    await expect(page.getByRole('row', { name: /^Member/ })).toHaveCount(0);
  });

  test('7.6 Bulk add: Bob, from the organization, with a role', async () => {
    const { page } = alice;
    await openArea(page, 'Members');
    await page.getByRole('button', { name: 'Add members' }).click();
    const dialog = page.getByRole('dialog', { name: `Add members to ${workspace}` });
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

  test('7.8 Bob enters the workspace; his organization role does not count there', async () => {
    const { page } = bob;
    await page.reload();
    await enterScope(page, workspace);
    await openArea(page, 'Members');
    await expect(page.getByText('Permission needed')).toBeVisible();
    await expect(page.getByText(`do not count in ${workspace}`)).toBeVisible();
  });

  test('7.9 A child organization: Alice opens the branch and enters it; roles above count there', async () => {
    execFileSync(
      'powershell',
      ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', join(repoRoot, 'scripts', 'dev-add-child-org.ps1'), '-Parent', organization, '-Name', childOrganization],
      { stdio: 'pipe' },
    );
    const { page } = alice;
    // Her organization's branch is open (she is a member there) and lists everything under it
    const picker = await openScopePicker(page);
    await expect(picker.getByRole('button', { name: `Close ${organization}` })).toBeVisible();
    await picker.getByRole('link', { name: new RegExp(`^${escape(childOrganization)}`) }).click();
    await expect(picker).toBeHidden();
    await expect(scopePath(page)).toContainText(childOrganization);
    // The picker keeps the page: she was on the workspace's Members
    await expect(page).toHaveURL(/\/s\/tenant:[0-9a-f-]{36}\/members$/);

    // Tenant inherits roles: Alice, Tenant Admin of the parent, may read here and sees its roles
    await openArea(page, 'Roles');
    await expect(page.getByRole('row', { name: /^Member/ })).toContainText(organization);
    await openArea(page, 'Members');
    await expect(page.getByRole('heading', { name: `Members of ${childOrganization}` })).toBeVisible();
  });

  test('7.10 Searching the picker shows a match with the branch leading to it', async () => {
    const { page } = alice;
    const picker = await openScopePicker(page);
    await picker.getByPlaceholder('Search by name').fill(workspace);
    await expect(picker.getByRole('link', { name: new RegExp(`^${escape(workspace)}`) })).toBeVisible();
    await expect(picker.getByText(organization, { exact: true })).toBeVisible();
    await picker.getByRole('button', { name: 'Close', exact: true }).click();
  });

  test('7.11 Sam manages the System members; the last System Admin stays', async ({ browser }) => {
    const samPerson = await openBrowser(browser, sam);
    try {
      const { page } = samPerson;
      await signIn(samPerson);
      await openArea(page, 'System members');
      await expect(page.getByRole('heading', { name: 'System members' })).toBeVisible();
      await expect(page).toHaveURL(/\/s\/system:[0-9a-f-]{36}\/system-members$/);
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

/** Creates a role from the Roles page; ends on the new role's page. */
async function createRole(page: Page, name: string, target: string | RegExp): Promise<void> {
  await page.getByRole('button', { name: 'New role' }).click();
  const dialog = page.getByRole('dialog', { name: 'New role' });
  await dialog.getByLabel('Name').fill(name);
  await dialog.getByLabel(target).check();
  await dialog.getByRole('button', { name: 'Create' }).click();
  await expect(page.getByRole('heading', { name, exact: true })).toBeVisible();
}
