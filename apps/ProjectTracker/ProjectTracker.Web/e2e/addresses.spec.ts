import { execFileSync } from 'node:child_process';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { expect, test, type Page } from '@playwright/test';
import { signInOnKeycloak } from './support/keycloak';
import { ensureKeycloakUser } from './support/keycloakAdmin';
import {
  createRole,
  createProject,
  escape,
  goHome,
  openArea,
  openBrowser,
  organizationPath,
  expectWhere,
  sendInvitations,
  signUpWithOrganization,
  type Person,
} from './support/app';
import { newUser, runId, sam, type TestUser } from './support/users';

/**
 * TESTING.md Part 11: addresses and the shell (GU-117). Links open the same page in a new tab, on the
 * shared host and on an organization's own host (`*.localhost`); keys in any case; a private project's
 * address answers as one that does not exist, also after access is lost; a System Admin works at System
 * on an organization's host.
 */

/**
 * The organization served on its own host. Its slug must be registered in the dev realm's redirect
 * URIs (apps/ProjectTracker/keycloak/realm.json: e2e-host.localhost:5173), so it is the same in every
 * run: the first run after a reset founds it, later runs sign in to it.
 */
const hostOrganization = 'E2E Host';
const hostSlug = 'e2e-host';
const hostAdmin: TestUser = { first: 'Host', last: 'E2E', email: 'e2e-host-admin@example.com', password: 'Test123!Test' };
const hostOrigin = `http://${hostSlug}.localhost:5173`;
const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..', '..', '..', '..');

test.describe.serial('Part 11: addresses and the shell', () => {
  const organization = `E2E Addresses ${runId}`;
  const project = `Web Store ${runId}`;
  let ann: Person;
  let ben: Person;
  let orgPath: string;
  let projectPath: string;

  test.beforeAll(async ({ browser }) => {
    ann = await openBrowser(browser, newUser('Ann'));
    ben = await openBrowser(browser, newUser('Ben'));
  });

  test.afterAll(async () => {
    await ann?.context.close().catch(() => undefined);
    await ben?.context.close().catch(() => undefined);
  });

  test('11.1 A link to a project page opens the same page in a new tab', async () => {
    const { page } = ann;
    await signUpWithOrganization(ann, organization);
    orgPath = await organizationPath(page, organization);
    projectPath = await createProject(page, organization, project);
    await openArea(page, 'Roles');
    await expect(page).toHaveURL(new RegExp(`${escape(projectPath)}/admin/roles$`));

    const tab = await ann.context.newPage();
    await tab.goto(new URL(page.url()).pathname);
    await expect(tab.getByRole('heading', { name: `Roles at ${project}` })).toBeVisible();
    await expectWhere(tab, { organization, project });
    await tab.close();
  });

  test('11.2 A key in lower case shows its stored form', async () => {
    const { page } = ann;
    const key = projectPath.split('/').pop()!;
    await page.goto(`${orgPath}/projects/${key.toLowerCase()}/admin/members`);
    await expect(page).toHaveURL(new RegExp(`${escape(projectPath)}/admin/members$`));
    await expect(page.getByRole('heading', { name: `Members of ${project}` })).toBeVisible();

    // An address that is no page at all
    await page.goto('/nope/admin/nothing');
    await expect(page.getByText('Page not found')).toBeVisible();
  });

  test("11.3 A project's address for someone who may not open it: the same answer as no project", async () => {
    const { page } = ben;
    await signUpWithOrganization(ben, `E2E Elsewhere ${runId}`);
    await page.goto(`${projectPath}/issues`);
    await expect(page.getByText('This page does not exist, or you cannot open it')).toBeVisible();
    await page.goto(`${orgPath}/projects/NOSUCH/issues`);
    await expect(page.getByText('This page does not exist, or you cannot open it')).toBeVisible();
  });

  test('11.4 Losing access while the address is cached: the next page refuses', async () => {
    // Ann adds Ben to the project; Ben opens it, then Ann removes him
    await inviteToProject(ann.page, ben);
    await ben.page.goto(`${projectPath}/admin/settings`);
    await expectWhere(ben.page, { project });
    await ann.page.goto(`${projectPath}/admin/members`);
    await ann.page.getByRole('row', { name: /Ben E2E/ }).click();
    await ann.page.getByLabel('Details of Ben E2E').getByRole('button', { name: 'Remove' }).click();
    await ann.page.getByRole('dialog').getByRole('button', { name: 'Remove', exact: true }).click();
    await expect(ann.page.getByRole('row', { name: /Ben E2E/ })).toHaveCount(0);

    // A fresh page in his tab resolves again: the project is gone for him
    await ben.page.goto(`${projectPath}/admin/settings`);
    await expect(ben.page.getByText('This page does not exist, or you cannot open it')).toBeVisible();
  });

  test("11.5 An organization's own host: addresses without the slug, links in new tabs", async ({ browser }) => {
    const host = await openBrowser(browser, hostAdmin);
    try {
      const { page } = host;
      await ensureHostOrganization(host);
      const hostProject = await createHostProject(page);

      // The same project on the organization's own host: a new cookie, so a sign-in (silent at Keycloak)
      await page.goto(`${hostOrigin}${hostProject.replace(`/${hostSlug}`, '')}/issues`);
      await expect(page.getByRole('heading', { name: 'Sign in to open this page' })).toBeVisible();
      await page.getByRole('main').getByRole('button', { name: 'Sign in', exact: true }).click();
      // Keycloak still has the session from the shared host: back on the page without a form
      await expectWhere(page, { organization: hostOrganization });
      await expect(page).toHaveURL(new RegExp(`^${escape(hostOrigin)}/projects/[A-Z][A-Z0-9]+/issues$`));
      // Where am I works there too: the Issues tab and the project's sidebar link are the current ones
      const main = page.getByRole('main');
      await expect(main.getByRole('tablist', { name: 'Project views' }).getByRole('tab', { name: 'Issues', selected: true })).toBeVisible();
      await expect(page.getByRole('navigation', { name: 'Work' }).locator('a[aria-current="page"]')).toHaveAttribute('href', new URL(page.url()).pathname);

      // Links there drop the slug, and open in a new tab on the same host
      const forYou = page.getByRole('navigation', { name: 'Work' }).getByRole('link', { name: 'For you' });
      await expect(forYou).toHaveAttribute('href', '/for-you');
      const tab = await host.context.newPage();
      await tab.goto(`${hostOrigin}/admin/roles`);
      await expect(tab.getByRole('heading', { name: `Roles at ${hostOrganization}` })).toBeVisible();
      // Its settings menu marks the page there too (GU-166)
      await expect(tab.getByRole('navigation', { name: 'Organization settings' }).getByRole('link', { name: 'Roles' })).toHaveAttribute('aria-current', 'page');

      // A child organization opens on its parent's host; another organization does not
      const child = `E2E Host Child ${runId}`;
      const output = execFileSync(
        'powershell',
        ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', join(repoRoot, 'scripts', 'dev-add-child-org.ps1'), '-Parent', hostOrganization, '-Name', child],
        { stdio: 'pipe', encoding: 'utf8' },
      );
      const childSlug = /Slug: (\S+)/.exec(output)?.[1];
      expect(childSlug, "the child organization's slug").toBeDefined();
      await tab.goto(`${hostOrigin}/${childSlug}/for-you`);
      await expectWhere(tab, { organization: child, project: null });
      await tab.goto(`${hostOrigin}${orgPath}/for-you`);
      await expect(tab.getByText('This page does not exist, or you cannot open it')).toBeVisible();
      await tab.close();
    } finally {
      await host.context.close().catch(() => undefined);
    }
  });

  test("11.6 A System Admin at System on an organization's host", async ({ browser }) => {
    const admin = await openBrowser(browser, sam);
    try {
      const { page } = admin;
      await page.goto(`${hostOrigin}/system/admin/members`);
      await page.getByRole('button', { name: 'Sign in as a System Admin' }).click();
      await signInOnKeycloak(page, sam);
      await expect(page).toHaveURL(new RegExp(`^${escape(hostOrigin)}/system/admin/members`));
      await expect(page.getByRole('heading', { name: 'System members' })).toBeVisible();
      await expectWhere(page, { organization: 'System', project: null });
    } finally {
      await admin.context.close().catch(() => undefined);
    }
  });

  /** Ann adds Ben (signed in, in another organization) to the project from its Members page. */
  async function inviteToProject(page: Page, person: Person): Promise<void> {
    // Ben must be a member of the organization first: an invitation as a plain Member, accepted
    await page.goto(`${orgPath}/admin/roles`);
    await createRole(page, 'Member', `People in ${organization}`);
    await page.goto(`${orgPath}/admin/invitations`);
    await sendInvitations(page, [person.user.email], 'Member');
    const emails = (await (await page.request.get('/api/dev/invitation-emails')).json()) as { data: { to: string; acceptUrl: string }[] };
    const invitation = emails.data.find((e) => e.to === person.user.email)!;
    await person.page.goto(invitation.acceptUrl);
    await person.page.getByRole('button', { name: 'Accept invitation' }).click();
    await expect(person.page.getByText(/You joined/)).toBeVisible();

    await page.goto(`${projectPath}/admin/members`);
    await page.getByRole('button', { name: 'Add members' }).click();
    const add = page.getByRole('dialog', { name: `Add members to ${project}` });
    await add.getByRole('listitem').filter({ hasText: person.user.email }).getByRole('button').click();
    await add.getByRole('button', { name: 'Add 1 person' }).click();
    await expect(add).toBeHidden();
    await expect(page.getByRole('row', { name: /Ben E2E/ })).toBeVisible();
  }
});

/** The host admin is signed in on the shared host, a member of the host organization (founded once). */
async function ensureHostOrganization(host: Person): Promise<void> {
  await ensureKeycloakUser(host.user);
  const { page } = host;
  await page.goto('/session');
  const signedIn = await page.request.get('/auth/me').then((r) => r.ok());
  if (!signedIn) {
    await page.getByRole('button', { name: 'Sign in and ask for my password' }).click();
    await signInOnKeycloak(page, host.user);
    await expect(page).toHaveURL(/\/session$/);
  }
  const tenants = (await (await page.request.get('/auth/me/tenants')).json()) as { slug: string }[];
  if (!tenants.some((t) => t.slug === hostSlug)) {
    if (tenants.length === 0) {
      // A first sign-in left no organization: found it from the Session page
      await page.getByLabel('Name', { exact: true }).fill(hostOrganization);
      await page.getByRole('main').getByRole('button', { name: 'Create', exact: true }).click();
      await expect(page.getByText(`Created ${hostOrganization}`)).toBeVisible();
    }
  }
  const after = (await (await page.request.get('/auth/me/tenants')).json()) as { slug: string }[];
  expect(after.map((t) => t.slug), `the host organization ${hostSlug} (registered in the dev realm)`).toContain(hostSlug);
  await goHome(page);
}

/** A new project in the host organization, from its Projects page on the shared host. */
async function createHostProject(page: Page): Promise<string> {
  await page.goto(`/${hostSlug}/for-you`);
  return createProject(page, hostOrganization, `Host Project ${runId}`);
}

