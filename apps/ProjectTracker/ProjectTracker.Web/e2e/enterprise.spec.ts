import { expect, test, type BrowserContext, type Locator, type Page } from '@playwright/test';
import { createProject, createRole, openBrowser, pickOption, sendInvitations, signIn, type Person } from './support/app';
import { softDeleteEnterpriseTenant } from './support/devDatabase';
import { signInOnKeycloak } from './support/keycloak';
import {
  connectCorpIdp,
  CORP_ALIAS,
  CORP_IDP,
  deleteCorpIdpUser,
  deleteRealm,
  ensureKeycloakUser,
  getRealm,
  setKeycloakUserEnabled,
} from './support/keycloakAdmin';
import { newUser, runId, sam, type TestUser } from './support/users';

interface DevEmail {
  to: string;
  organizationName: string;
  roleName: string;
  acceptUrl: string;
}

/**
 * TESTING.md Part 16: enterprise organizations (GU-69 part 1). Sam, a System Admin, creates one from
 * System › Organizations: the slug and the address are suggested, the organization gets its own realm
 * (with the dev password length and session times), and its first admin an invitation whose link is on
 * the organization's host. Then the first-admin dialog: Resend, Revoke, and Invite someone else; a taken
 * slug is refused. Part 2: the first admin accepts on the organization's host, through its realm, and the realm closes
 * registration; the panel then shows it and the realm's console. With invited people only, someone not invited is refused
 * on the organization's host and offered Sign out. The first admin invites two people at once; one opens the link on the
 * shared address, is sent to the organization's host, and joins through its realm.
 *
 * Afterwards the realm is deleted and the organization soft-deleted (there is no offboarding yet), so
 * runs do not fill auth.enterprise.max-organizations or Keycloak.
 */
test.describe.serial('Part 16: enterprise organizations', () => {
  const organization = `E2E Enterprise ${runId}`;
  const slug = `e2e-enterprise-${runId}`;
  const firstAdmin = `e2e-first-admin-${runId}@example.com`;
  const secondAdmin = `e2e-second-admin-${runId}@example.com`;
  let sammy: Person;
  let tenantId: string | undefined;
  // The first admin's browser, signed in on the organization's host (16.6), for its sign-in settings (16.7)
  let firstAdminContext: BrowserContext | undefined;
  let firstAdminPage: Page | undefined;

  const realmName = () => `org-${tenantId!.replace(/-/g, '')}`;

  test.beforeAll(async ({ browser }) => {
    sammy = await openBrowser(browser, sam);
  });

  test.afterAll(async () => {
    await sammy?.context.close().catch(() => undefined);
    await firstAdminContext?.close().catch(() => undefined);
    if (tenantId) {
      await deleteRealm(realmName());
      softDeleteEnterpriseTenant(tenantId);
    }
  });

  test('16.1 Sam creates an enterprise organization', async () => {
    const { page } = sammy;
    await signIn(sammy);
    await page.goto('/system/admin/organizations');
    await page.getByRole('button', { name: 'New enterprise organization' }).click();
    const dialog = page.getByRole('dialog', { name: 'New enterprise organization' });

    // The slug comes from the name, and the address from the slug
    await dialog.getByLabel('Organization name').fill(organization);
    await expect(dialog.getByLabel('Slug')).toHaveValue(slug);
    await expect(dialog.getByText(`Its address: http://${slug}.localhost:5173`)).toBeVisible();
    await dialog.getByLabel("First admin's email").fill(firstAdmin);

    const created = page.waitForResponse((r) => r.request().method() === 'POST' && new URL(r.url()).pathname === '/api/organizations/enterprise');
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();
    const response = await created;
    expect(response.status()).toBe(201);
    tenantId = ((await response.json()) as { data: { id: string } }).data.id;

    await expect(dialog.getByText(`An invitation was sent to its first admin, ${firstAdmin}.`)).toBeVisible();
    await expect(dialog.getByText(`http://${slug}.localhost:5173`)).toBeVisible();
    // The first admin's link, shown once for the creator to pass on (part 3)
    const shownLink = await dialog.getByLabel("First admin's link").inputValue();
    await dialog.getByRole('button', { name: 'Done' }).click();
    await expect(dialog).toBeHidden();

    // Its first admin's invitation: Tenant Admin, with a link on the organization's own host
    const invitation = await latestEmailTo(page, firstAdmin);
    expect(invitation.organizationName).toBe(organization);
    expect(invitation.roleName).toBe('Tenant Admin');
    expect(invitation.acceptUrl).toMatch(new RegExp(`^http://${slug}\\.localhost:5173/invite/`));
    expect(shownLink).toBe(invitation.acceptUrl);
  });

  test('16.2 It has its own realm, with the deployment settings', async () => {
    const realm = await getRealm(realmName());
    expect(realm, 'the organization realm').not.toBeNull();
    expect(realm!.enabled).toBe(true);
    expect(realm!.displayName).toBe(organization);
    // The dev values (DevSettingsSeeder): password length 8, token lifetime 120 minutes as the idle timeout
    expect(realm!.passwordPolicy).toContain('length(8)');
    expect(realm!.ssoSessionIdleTimeout).toBe(120 * 60);
  });

  test('16.3 The list marks it Enterprise; its first admin is pending', async () => {
    const { page } = sammy;
    const row = await organizationRow(page, organization);
    await expect(row.getByText('Enterprise', { exact: true })).toBeVisible();
    await row.getByRole('button', { name: 'First admin' }).click();
    const panel = page.getByRole('dialog', { name: `First admin of ${organization}` });
    await expect(panel.getByText(firstAdmin)).toBeVisible();
    await expect(panel.getByText(/· Pending/)).toBeVisible();
    await panel.getByRole('button', { name: 'Close' }).click();
  });

  test('16.4 Resend sends a new link', async () => {
    const { page } = sammy;
    const before = await latestEmailTo(page, firstAdmin);
    const panel = await openFirstAdmin(page);
    await panel.getByRole('button', { name: 'Resend' }).click();
    await expect(panel.getByText('The invitation was sent again with a new link.')).toBeVisible();
    const after = await latestEmailTo(page, firstAdmin);
    expect(after.acceptUrl).not.toBe(before.acceptUrl);
    await expect(panel.getByLabel("First admin's link")).toHaveValue(after.acceptUrl);
    expect(after.acceptUrl).toMatch(new RegExp(`^http://${slug}\\.localhost:5173/invite/`));
    await panel.getByRole('button', { name: 'Close' }).click();
  });

  test('16.5 Revoke, then invite someone else', async () => {
    const { page } = sammy;
    const panel = await openFirstAdmin(page);
    await panel.getByRole('button', { name: 'Revoke' }).click();
    await expect(panel.getByText('The invitation was revoked; its link no longer works.')).toBeVisible();
    await expect(panel.getByText(/· Revoked/)).toBeVisible();
    await expect(panel.getByRole('button', { name: 'Resend' })).toBeHidden();

    await panel.getByLabel("First admin's email").fill(secondAdmin);
    await panel.getByRole('button', { name: 'Invite', exact: true }).click();
    await expect(panel.getByText(`An invitation was sent to ${secondAdmin}.`)).toBeVisible();
    await expect(panel.getByText(/· Pending/)).toBeVisible();
    const invitation = await latestEmailTo(page, secondAdmin);
    expect(invitation.acceptUrl).toMatch(new RegExp(`^http://${slug}\\.localhost:5173/invite/`));
    await expect(panel.getByLabel("First admin's link")).toHaveValue(invitation.acceptUrl);
    await panel.getByRole('button', { name: 'Close' }).click();
  });

  test('16.6 The first admin accepts on the organization\'s host; the realm closes registration (part 2)', async ({ browser }) => {
    const { page } = sammy;
    const invitation = await latestEmailTo(page, secondAdmin);
    // The account in the organization's realm, made verified so Keycloak sends no email (as the other tests do)
    const admin = { first: 'Second', last: 'Admin', email: secondAdmin, password: 'Test123!Test' };
    await ensureKeycloakUser(admin, realmName());
    // The first admin's browser stays open for 16.7 (closed in afterAll)
    firstAdminContext = await browser.newContext();
    const invitee = await firstAdminContext.newPage();
    firstAdminPage = invitee;
    await invitee.goto(invitation.acceptUrl);
    expect(new URL(invitee.url()).host).toBe(`${slug}.localhost:5173`);
    await invitee.getByRole('button', { name: 'Accept invitation' }).click();
    // The sign-in is the organization's realm, not the shared one
    await invitee.waitForURL(new RegExp(`/realms/${realmName()}/`));
    await signInOnKeycloak(invitee, admin);
    await expect(invitee.getByText(`You joined ${organization}.`)).toBeVisible();

    // Registration closes as the first admin joins
    await expect.poll(async () => (await getRealm(realmName()))?.registrationAllowed, { timeout: 15_000 }).toBe(false);
    const panel = await openFirstAdmin(page);
    await expect(panel.getByText(/· Accepted/)).toBeVisible();
    await expect(panel.getByTestId('realm-registration')).toContainText("Registration in the organization's realm closed");
    await expect(panel.getByRole('link', { name: "Open the realm's console" }))
      .toHaveAttribute('href', new RegExp(`/admin/${realmName()}/console/$`));
    await panel.getByRole('button', { name: 'Close' }).click();
  });

  test('16.7 Invited people only: someone not invited is refused and offered Sign out (part 2)', async ({ browser }) => {
    // The first admin sets who may join, on Organization › Sign-in
    const admin = firstAdminPage!;
    await admin.goto(`http://${slug}.localhost:5173/admin/sign-in`);
    await expect(admin.getByRole('heading', { name: `Sign-in for ${organization}` })).toBeVisible();
    await admin.getByRole('radio', { name: 'Invited people only' }).check();
    await admin.getByRole('button', { name: 'Save' }).click();
    await expect(admin.getByText('Saved.')).toBeVisible();

    // Someone with an account in the realm (as the company's sign-in would make it), but no invitation
    const outsider = { first: 'Outside', last: 'Person', email: `e2e-outsider-${runId}@example.com`, password: 'Test123!Test' };
    await ensureKeycloakUser(outsider, realmName());
    const context = await browser.newContext();
    try {
      const page = await context.newPage();
      await page.goto(`http://${slug}.localhost:5173/sign-in`);
      await expect(page.getByText('Sign up')).toBeHidden();
      await page.getByRole('main').getByRole('button', { name: 'Sign in', exact: true }).click();
      await signInOnKeycloak(page, outsider);
      await expect(page.getByText('The sign-in did not complete: INVITATION_REQUIRED')).toBeVisible();
      await expect(page.getByText('This organization lets in invited people only.')).toBeVisible();
      await expect(page.getByRole('button', { name: 'Sign out' })).toBeVisible();
    } finally {
      await context.close();
    }
  });

  test('16.8 The first admin invites people; a link opened on the shared address moves to the host (part 2)', async ({ browser }) => {
    const admin = firstAdminPage!;
    const host = `http://${slug}.localhost:5173`;
    await admin.goto(`${host}/admin/roles`);
    await createRole(admin, 'Member', `People in ${organization}`);
    const ana = { first: 'Ana', last: 'Invited', email: `e2e-invited-ana-${runId}@example.com`, password: 'Test123!Test' };
    const ben = `e2e-invited-ben-${runId}@example.com`;
    await admin.goto(`${host}/admin/invitations`);
    const links = await sendInvitations(admin, [ana.email, ben], 'Member');

    // The link (shown once on the page, and emailed) is on the organization's host; open it on the shared address instead
    const invitation = await latestEmailTo(sammy.page, ana.email);
    expect(links[ana.email]).toBe(invitation.acceptUrl);
    expect(links[ana.email]).toMatch(new RegExp(`^http://${slug}\\.localhost:5173/invite/`));
    const onShared = new URL(links[ana.email]!);
    onShared.host = 'localhost:5173';
    // Her account in the organization's realm, as the company's sign-in would make it
    await ensureKeycloakUser(ana, realmName());
    const context = await browser.newContext();
    try {
      const page = await context.newPage();
      await page.goto(onShared.toString());
      await page.waitForURL(new RegExp(`^http://${slug}\\.localhost:5173/invite/`));
      await expect(page.getByText(`Join ${organization} as Member.`)).toBeVisible();
      await page.getByRole('button', { name: 'Accept invitation' }).click();
      await page.waitForURL(new RegExp(`/realms/${realmName()}/`));
      await signInOnKeycloak(page, ana);
      await expect(page.getByText(`You joined ${organization}.`)).toBeVisible();
    } finally {
      await context.close();
    }

    // Resend shows Ben's new link once (part 3); the old one stops working
    const benRow = admin.getByRole('row').filter({ hasText: ben });
    await benRow.getByRole('button', { name: 'Resend' }).click();
    const resent = admin.getByRole('dialog', { name: 'New invitation link' });
    await expect(resent).toBeVisible();
    await expect(resent.getByLabel('Link')).toHaveValue((await latestEmailTo(sammy.page, ben)).acceptUrl);
    expect(await resent.getByLabel('Link').inputValue()).not.toBe(links[ben]);
    await resent.getByRole('button', { name: 'Done' }).click();
  });

  test('16.9 A slug in use is refused', async () => {
    const { page } = sammy;
    await page.getByRole('button', { name: 'New enterprise organization' }).click();
    const dialog = page.getByRole('dialog', { name: 'New enterprise organization' });
    await dialog.getByLabel('Organization name').fill(`${organization} Again`);
    await dialog.getByLabel('Slug').fill(slug);
    await dialog.getByLabel("First admin's email").fill(firstAdmin);
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();
    await expect(dialog.getByText('An organization already uses this slug.')).toBeVisible();
    await dialog.getByRole('button', { name: 'Cancel' }).click();
    await expect(dialog).toBeHidden();
  });
});

/**
 * TESTING.md Part 16 (GU-69 part 3): a company on `corp-idp` (the dev-only pretend company sign-in system), from
 * self-service to a leaver, with none of our staff involved. An ordinary person creates the organization from the
 * Create your organization page and copies its first admin's link; the first admin accepts and registers; `corp-idp` is connected to
 * the organization's realm (through Keycloak's admin API, as the guide tells an admin to in the console) and named on
 * Organization › Sign-in; an employee signs in through it, joins with the default role and works; the first admin's
 * password account and company account become one; the password sign-in stays reachable; a leaver cannot sign in.
 * Cleans up its realm, its organization and its `corp-idp` accounts.
 */
test.describe.serial('Part 16B: a company on corp-idp', () => {
  const organization = `E2E Company ${runId}`;
  const slug = `e2e-company-${runId}`;
  const host = `http://${slug}.localhost:5173`;
  const creator = newUser('Creator');
  // The first admin: a password account of the organization's realm and an account of the company's, one email
  const firstAdmin = newUser('Firstadmin');
  const employee = newUser('Employee');
  const leaver = newUser('Leaver');
  const project = `Company project ${runId}`;
  let owner: Person;
  let adminContext: BrowserContext | undefined;
  let admin: Page;
  let tenantId: string | undefined;
  let firstAdminLink: string;
  let firstAdminUserId: string;
  let projectPath: string;

  const realmName = () => `org-${tenantId!.replace(/-/g, '')}`;

  test.beforeAll(async ({ browser }) => {
    owner = await openBrowser(browser, creator);
  });

  test.afterAll(async () => {
    await owner?.context.close().catch(() => undefined);
    await adminContext?.close().catch(() => undefined);
    if (tenantId) {
      await deleteRealm(realmName());
      softDeleteEnterpriseTenant(tenantId);
    }
    for (const person of [firstAdmin, employee, leaver]) {
      await deleteCorpIdpUser(person.email);
    }
  });

  test('16B.1 An ordinary person creates the organization from Create your organization and copies its first admin\'s link', async () => {
    const { page } = owner;
    await signIn(owner);
    await page.goto('/welcome');
    const panel = page.getByRole('main');
    await panel.getByRole('button', { name: 'Create an enterprise organization' }).click();
    const dialog = page.getByRole('dialog', { name: 'New enterprise organization' });
    await dialog.getByLabel('Organization name').fill(organization);
    await expect(dialog.getByLabel('Slug')).toHaveValue(slug);
    await dialog.getByLabel("First admin's email").fill(firstAdmin.email);
    const created = page.waitForResponse((r) => r.request().method() === 'POST' && new URL(r.url()).pathname === '/api/organizations/enterprise');
    await dialog.getByRole('button', { name: 'Create', exact: true }).click();
    const response = await created;
    expect(response.status()).toBe(201);
    tenantId = ((await response.json()) as { data: { id: string } }).data.id;

    firstAdminLink = await dialog.getByLabel("First admin's link").inputValue();
    expect(firstAdminLink).toMatch(new RegExp(`^${host.replace(/\./g, '\\.')}/invite/`));
    await dialog.getByRole('button', { name: 'Done' }).click();

    // The creator's own organizations, with the first admin pending and the First admin panel
    const mine = page.getByRole('list', { name: 'Your enterprise organizations' }).getByRole('listitem').filter({ hasText: organization });
    await expect(mine).toContainText(`First admin ${firstAdmin.email}: Pending.`);
    await expect(mine.getByRole('button', { name: 'First admin' })).toBeVisible();
  });

  test('16B.2 The first admin accepts on the host and registers; registration closes', async ({ browser }) => {
    await ensureKeycloakUser(firstAdmin, realmName());
    adminContext = await browser.newContext();
    admin = await adminContext.newPage();
    await admin.goto(firstAdminLink);
    await admin.getByRole('button', { name: 'Accept invitation' }).click();
    await admin.waitForURL(new RegExp(`/realms/${realmName()}/`));
    await signInOnKeycloak(admin, firstAdmin);
    await expect(admin.getByText(`You joined ${organization}.`)).toBeVisible();
    firstAdminUserId = (await me(admin)).userId;
    await expect.poll(async () => (await getRealm(realmName()))?.registrationAllowed, { timeout: 15_000 }).toBe(false);

    // The creator no longer manages the first admin: the organization's admins take over
    await owner.page.reload();
    const mine = owner.page.getByRole('list', { name: 'Your enterprise organizations' }).getByRole('listitem').filter({ hasText: organization });
    await expect(mine).toContainText(`Its first admin, ${firstAdmin.email}, has joined.`);
    await expect(mine.getByRole('button', { name: 'First admin' })).toHaveCount(0);
  });

  test('16B.3 The first admin connects the company sign-in, sets a default role and opens a project', async () => {
    await connectCorpIdp(realmName());
    // From the gear, as the walkthrough does: an enterprise organization's settings open on Sign-in (GU-166)
    await admin.goto(`${host}/`);
    await admin.getByRole('banner').getByRole('button', { name: 'Settings', exact: true }).click();
    await admin.getByRole('menuitem', { name: 'Organization settings' }).click();
    await expect(admin).toHaveURL(`${host}/admin/sign-in`);
    const settingsMenu = admin.getByRole('navigation', { name: 'Organization settings' });
    await expect(settingsMenu.getByRole('link', { name: 'Sign-in' })).toHaveAttribute('aria-current', 'page');
    // GU-162: an enterprise organization has no join links; by its address, the page says so and how people join
    await expect(settingsMenu.getByRole('link', { name: 'Invitations' })).toBeVisible();
    await expect(settingsMenu.getByRole('link', { name: 'Join links' })).toHaveCount(0);
    await admin.goto(`${host}/admin/join-links`);
    await expect(admin.getByText('Join links are not available in an enterprise organization.', { exact: false })).toBeVisible();
    await admin.goto(`${host}/admin/sign-in`);
    await admin.getByRole('textbox', { name: 'Company sign-in' }).fill(CORP_ALIAS);
    await admin.getByRole('button', { name: 'Save' }).click();
    await expect(admin.getByText(/^Saved\./)).toBeVisible();

    await admin.goto(`${host}/admin/roles`);
    await createRole(admin, 'Member', `People in ${organization}`);
    await admin.goto(`${host}/admin/roles`);
    await admin.getByRole('button', { name: 'Set', exact: true }).click();
    const choose = admin.getByRole('dialog', { name: 'Default role' });
    await pickOption(admin, choose, 'Role', 'Member');
    await choose.getByRole('button', { name: 'Save' }).click();
    await expect(choose).toBeHidden();

    // A project every member can work in
    await admin.goto(`${host}/`);
    projectPath = await createProject(admin, organization, project);
    await admin.goto(`${host}${projectPath}/admin/project`);
    const access = admin.getByRole('region', { name: 'Access' });
    await pickOption(admin, access, 'Who can open the project', 'Open');
    await access.getByRole('button', { name: 'Save access' }).click();
    await expect(access.getByRole('button', { name: 'Save access' })).toBeDisabled();
  });

  test('16B.4 An employee signs in through the company, joins with the default role, and works', async ({ browser }) => {
    await ensureKeycloakUser(employee, CORP_IDP);
    const context = await browser.newContext();
    try {
      const page = await context.newPage();
      await page.goto(`${host}/sign-in`);
      await page.getByRole('main').getByRole('button', { name: 'Sign in', exact: true }).click();
      // Straight to the company's sign-in (the hint), not the realm's own page
      await page.waitForURL(new RegExp(`/realms/${CORP_IDP}/`));
      await signInOnKeycloak(page, employee);
      expect(new URL(page.url()).host).toBe(`${slug}.localhost:5173`);
      await expect.poll(async () => (await me(page)).roles ?? []).toContain('Member');

      await page.goto(`${host}${projectPath}/issues`);
      await page.getByRole('main').getByRole('button', { name: 'Create issue' }).click();
      const dialog = page.getByRole('dialog', { name: 'Create issue' });
      await dialog.getByLabel('Title').fill('Printer on floor 3 jams');
      await dialog.getByRole('button', { name: 'Create', exact: true }).click();
      await expect(page.getByRole('region', { name: 'Issues' }).getByText('Printer on floor 3 jams')).toBeVisible();
    } finally {
      await context.close();
    }
  });

  test('16B.5 The first admin signs in through the company: one account, the same user', async () => {
    await ensureKeycloakUser(firstAdmin, CORP_IDP);
    await admin.getByRole('banner').getByRole('button', { name: 'Account', exact: true }).click();
    await admin.getByRole('menuitem', { name: 'Sign out' }).click();
    // Sign out ends with its own redirects (Keycloak's logout and back): wait for them, or the next page load races them
    await expect(admin.getByText('You are signed out.')).toBeVisible();
    await admin.goto(`${host}/sign-in`);
    await admin.getByRole('main').getByRole('button', { name: 'Sign in', exact: true }).click();
    await admin.waitForURL(new RegExp(`/realms/${CORP_IDP}/`));
    await signInThroughCorpLinkingAccounts(admin, firstAdmin);

    const now = await me(admin);
    expect(now.userId, 'the provider account was linked to the password account, not made a second user').toBe(firstAdminUserId);
  });

  test('16B.6 The password sign-in stays reachable', async ({ browser }) => {
    const context = await browser.newContext();
    try {
      const page = await context.newPage();
      await page.goto(`${host}/sign-in`);
      await page.getByRole('button', { name: 'Sign in with a password account' }).click();
      await page.waitForURL(new RegExp(`/realms/${realmName()}/`));
      await expect(page.locator('#password')).toBeVisible();
    } finally {
      await context.close();
    }
  });

  test('16B.7 A leaver the company disabled cannot sign in again', async ({ browser }) => {
    await ensureKeycloakUser(leaver, CORP_IDP);
    await setKeycloakUserEnabled(leaver.email, false, CORP_IDP);
    const context = await browser.newContext();
    try {
      const page = await context.newPage();
      // Signed out, the organization's own address goes straight to the company's sign-in (GU-167, Q7)
      await page.goto(`${host}/`);
      await page.waitForURL(new RegExp(`/realms/${CORP_IDP}/`));
      await page.locator('#username').fill(leaver.email);
      await page.locator('#password').fill(leaver.password);
      await page.locator('input[type=submit], button[type=submit]').first().click();
      await expect(page.getByText(/Account is disabled/i)).toBeVisible();
      expect(new URL(page.url()).pathname).toContain(`/realms/${CORP_IDP}/`);
    } finally {
      await context.close();
    }
  });
});

/**
 * The signed-in person on the page's host (GET /auth/me there), read from inside the page: Node, which
 * `page.request` uses, does not resolve `*.localhost` subdomains the way the browser does.
 */
async function me(page: Page): Promise<{ userId: string; roles?: string[] }> {
  const result = await page.evaluate(async () => {
    const response = await fetch('/auth/me', { credentials: 'include' });
    return { status: response.status, body: response.ok ? await response.text() : '' };
  });
  expect(result.status, `GET ${new URL(page.url()).origin}/auth/me`).toBe(200);
  const body = JSON.parse(result.body) as { data?: { userId: string; roles?: string[] }; userId?: string; roles?: string[] };
  return body.data ?? (body as { userId: string; roles?: string[] });
}

/**
 * Signs in on `corp-idp`'s form as `user`, whose email is also a password account of the organization's realm; Keycloak's
 * first broker login then offers to link the two, which the person confirms by signing in with that password.
 */
async function signInThroughCorpLinkingAccounts(page: Page, user: TestUser): Promise<void> {
  await page.locator('#username').fill(user.email);
  await page.locator('#password').fill(user.password);
  await page.locator('input[type=submit], button[type=submit]').first().click();
  // Account already exists: Add to existing account. Keycloak first offers to confirm by email (it says the email was
  // sent, or that it could not be); Try Another Way, then Username and password (Link your account by logging in),
  // confirms it with the realm account's password instead (Keycloak 26.3)
  await page.getByRole('button', { name: /Add to existing account/i }).click();
  await page.getByRole('link', { name: /Try Another Way/i }).or(page.getByRole('button', { name: /Try Another Way/i })).click();
  await page.getByText('Link your account by logging in.').click();
  await page.locator('#password').fill(user.password);
  await page.locator('input[type=submit], button[type=submit]').first().click();
  await page.waitForURL((url) => !url.host.startsWith('localhost:8080'));
}

/** The organization's row on System › Organizations, found with the list's search. */
async function organizationRow(page: Page, name: string): Promise<Locator> {
  await page.goto('/system/admin/organizations');
  await page.getByLabel('Search').fill(name);
  const row = page.getByRole('list', { name: 'Organizations' }).locator('> div').filter({ hasText: name });
  await expect(row).toHaveCount(1);
  return row;
}

async function openFirstAdmin(page: Page): Promise<Locator> {
  const organization = `E2E Enterprise ${runId}`;
  const row = await organizationRow(page, organization);
  await row.getByRole('button', { name: 'First admin' }).click();
  const panel = page.getByRole('dialog', { name: `First admin of ${organization}` });
  await expect(panel).toBeVisible();
  return panel;
}

/** The newest email the dev mailbox kept for an address. */
async function latestEmailTo(page: Page, to: string): Promise<DevEmail> {
  const emails = (await (await page.request.get('/api/dev/invitation-emails')).json()) as { data: (DevEmail & { sentAt: string })[] };
  const mine = emails.data.filter((e) => e.to === to).sort((a, b) => b.sentAt.localeCompare(a.sentAt));
  expect(mine.length, `an email to ${to}`).toBeGreaterThan(0);
  return mine[0]!;
}
