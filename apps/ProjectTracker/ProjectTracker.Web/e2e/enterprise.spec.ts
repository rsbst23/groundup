import { expect, test, type BrowserContext, type Locator, type Page } from '@playwright/test';
import { createRole, openBrowser, sendInvitations, signIn, type Person } from './support/app';
import { softDeleteEnterpriseTenant } from './support/devDatabase';
import { signInOnKeycloak } from './support/keycloak';
import { deleteRealm, ensureKeycloakUser, getRealm } from './support/keycloakAdmin';
import { runId, sam } from './support/users';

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
      await page.goto(`http://${slug}.localhost:5173/session`);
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
