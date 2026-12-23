import { expect, test } from '@playwright/test';
import { openBrowser, signIn } from '../e2e/support/app';
import { sam, type TestUser } from '../e2e/support/users';
import { Director } from './lib/director';
import { confirmEmail, devEnv, realmOf, removeEnterpriseOrganization, setSystemSetting } from './lib/devStack';
import { codeSlide, columnsSlide, endSlide, listSlide, titleSlide } from './lib/slides';

/**
 * Video 3a, "Creating an enterprise organization" (`.kiro/specs/demo-videos/03a-creating-an-enterprise-organization.md`):
 * Olive creates Acme's enterprise organization on the shared address, Acme gets its own realm, and Ada, its first
 * admin, accepts on Acme's address and registers in Acme's realm.
 */

const olive: TestUser = { first: 'Olive', last: 'Owner', email: 'robertsbeck1979+owner@gmail.com', password: 'Owner123!Owner' };
const ada: TestUser = { first: 'Ada', last: 'Admin', email: 'robertsbeck1979+acme-admin@gmail.com', password: 'Corp123!Corp' };
const ORGANIZATION = 'Acme';
const SLUG = 'acme';
const HOST = `http://${SLUG}.localhost:5173`;

test('03a Creating an enterprise organization', async ({ browser }) => {
  // ---- Off camera: a clean Acme, and email for its realm ----
  await removeEnterpriseOrganization(SLUG);
  const smtpPassword = devEnv('KC_SMTP_PASSWORD');
  if (smtpPassword) {
    const admin = await openBrowser(browser, sam);
    await signIn(admin);
    await setSystemSetting(admin.page, 'auth.enterprise.smtp-password', smtpPassword);
    await admin.context.close();
  }

  const d = new Director(browser, '03a-creating-an-enterprise-organization');
  const slides = await d.actor('slides', false);
  const oliveBrowser = await d.actor('olive');
  const keycloak = await d.actor('keycloak');
  const adaBrowser = await d.actor('ada');

  await signIn({ user: olive, context: oliveBrowser.context, page: oliveBrowser.page });
  await keycloak.page.goto('http://localhost:8080/admin/master/console/');
  await keycloak.page.locator('#username').fill('admin');
  await keycloak.page.locator('#password').fill('admin');
  await keycloak.page.locator('#kc-login, button[type=submit]').first().click();
  await expect(keycloak.page.getByRole('link', { name: 'Manage realms' })).toBeVisible();

  // ---- Scene 1: title ----
  await slides.show(titleSlide('Enterprise organizations', 'Part 1: creating one, with no staff involved'));
  await d.scene({ on: slides, narration: 'GroundUp, enterprise organizations. Part one: creating one.', tailMs: 900 }, async () => {});

  // ---- Scene 2: standard and enterprise ----
  await slides.show(
    columnsSlide('Two kinds of organization', [
      {
        id: 'standard',
        title: 'Standard',
        items: ['**The shared sign-in:** one realm for every standard organization', 'People sign up, then create or join organizations', 'A shared address, or one of its own'],
      },
      {
        id: 'enterprise',
        title: 'Enterprise',
        items: [
          '**Its own realm:** its own users, sessions and keys',
          '**Its own identity providers:** Entra ID, Okta, Google Workspace',
          'People sign in with their **work account**',
        ],
      },
    ]),
  );
  await d.scene(
    {
      on: slides,
      narration:
        'A GroundUp application has two kinds of organization. A standard one uses the shared sign-in: people sign up once, then create organizations or join them. ' +
        "An enterprise one gets a sign-in realm of its own, separate from everyone else's. " +
        'So the company can connect its own identity provider, like Entra ID or Okta, and its people sign in with their work accounts. ' +
        'In most products, setting that up takes a support ticket and an engineer. In GroundUp, the customer does it.',
    },
    async (run) => {
      await run.at(0.05);
      await slides.highlightSlide('standard');
      await run.at(0.3);
      await slides.highlightSlide('enterprise');
      await run.at(0.78);
      await slides.caption('Standard: the shared realm. Enterprise: its own realm and identity providers.');
    },
  );

  // ---- Scene 3: Olive creates the organization ----
  let tenantId = '';
  let firstAdminLink = '';
  await d.scene(
    {
      on: oliveBrowser,
      narration:
        "Olive works for Acme. She signs in on the shared address and creates Acme's enterprise organization. " +
        'She names it, GroundUp suggests its address, and she names the person who will run it. ' +
        'Behind that one click, GroundUp creates a new sign-in realm in Keycloak, registers the app in it, and invites the first admin. ' +
        'If any step fails, everything is undone. Olive is not a member: she only set it up.',
    },
    async (run) => {
      const page = oliveBrowser.page;
      await oliveBrowser.caption('Self-service: no staff involved.');
      await oliveBrowser.click(page.getByRole('main').getByRole('button', { name: 'Create an enterprise organization' }));
      const dialog = page.getByRole('dialog', { name: 'New enterprise organization' });
      await oliveBrowser.type(dialog.getByLabel('Organization name'), ORGANIZATION);
      await expect(dialog.getByLabel('Slug')).toHaveValue(SLUG);
      await oliveBrowser.highlight(dialog.getByText(/Its address/));
      await run.at(0.3);
      await oliveBrowser.highlight();
      await oliveBrowser.type(dialog.getByLabel("First admin's email"), ada.email);
      const created = page.waitForResponse((r) => r.request().method() === 'POST' && new URL(r.url()).pathname === '/api/organizations/enterprise');
      await run.at(0.42);
      await oliveBrowser.click(dialog.getByRole('button', { name: 'Create', exact: true }));
      const response = await created;
      expect(response.status()).toBe(201);
      tenantId = ((await response.json()) as { data: { id: string } }).data.id;
      const link = dialog.getByLabel("First admin's link");
      firstAdminLink = await link.inputValue();
      await oliveBrowser.caption('A realm, an app client and an invitation, or nothing at all.');
      await oliveBrowser.highlight(link);
      await run.at(0.82);
      await oliveBrowser.click(dialog.getByRole('button', { name: 'Done' }));
      const mine = page.getByRole('list', { name: 'Your enterprise organizations' }).getByRole('listitem').filter({ hasText: ORGANIZATION });
      await expect(mine).toContainText('Pending');
      await oliveBrowser.highlight(mine);
    },
  );

  // ---- Scene 4: its own realm ----
  await d.scene(
    { on: keycloak, narration: 'In Keycloak, Acme now has a realm of its own: its own users, passwords, sessions and signing keys.' },
    async () => {
      const page = keycloak.page;
      await keycloak.click(page.getByRole('link', { name: 'Manage realms' }));
      const row = page.getByRole('row').filter({ hasText: realmOf(tenantId) }).or(page.getByRole('row').filter({ hasText: ORGANIZATION })).first();
      await expect(row).toBeVisible();
      await keycloak.caption('One realm per enterprise organization.');
      await keycloak.highlight(row);
    },
  );

  // ---- Scene 5: Ada, the first admin ----
  await d.scene(
    {
      on: adaBrowser,
      narration:
        "Ada runs IT at Acme. Her link opens on Acme's address, and she registers in Acme's realm, not in the shared one. " +
        "Acme's realm sends her its own verification email. Now she is Acme's admin, and GroundUp closes registration in the realm: " +
        "from here on, Acme's people come from Acme's own sign-in system. That is part two.",
    },
    async (run) => {
      const page = adaBrowser.page;
      await page.goto(firstAdminLink);
      await adaBrowser.caption(`Acme's address: ${SLUG}.localhost:5173`);
      const join = page.getByText(/Join/).first();
      await expect(join).toBeVisible();
      await adaBrowser.highlight(join);
      await adaBrowser.click(page.getByRole('button', { name: 'Accept invitation' }));
      await page.waitForURL(new RegExp(`/realms/${realmOf(tenantId)}/`));
      await adaBrowser.caption("Acme's own realm, not the shared one.");
      await adaBrowser.highlight(page.locator('#kc-header-wrapper, #kc-header, h1').first());
      await adaBrowser.type(page.locator('#password'), ada.password);
      await adaBrowser.type(page.locator('#password-confirm'), ada.password);
      if ((await page.locator('#email').inputValue()) === '') {
        await adaBrowser.type(page.locator('#email'), ada.email);
      }
      await adaBrowser.type(page.locator('#firstName'), ada.first);
      await adaBrowser.type(page.locator('#lastName'), ada.last);
      await adaBrowser.highlight();
      await adaBrowser.click(page.locator('input[type=submit], button[type=submit]').first());
      await expect(page.getByText(/verify|verification|email/i).first()).toBeVisible();
      await adaBrowser.pause(1800);
      await run.cut(async () => {
        await confirmEmail(realmOf(tenantId), ada.email);
        await page.reload();
        await expect(page.getByText(`You joined ${ORGANIZATION}.`)).toBeVisible();
      });
      await adaBrowser.caption('Registration closes after the first admin.');
      await adaBrowser.highlight(page.getByText(`You joined ${ORGANIZATION}.`));
      await run.at(0.7);
      await adaBrowser.click(page.getByRole('main').getByRole('link', { name: 'Session' }));
      const role = page.getByText('Tenant Admin').first();
      await expect(role).toBeVisible();
      await adaBrowser.highlight(role);
    },
  );

  // ---- Scene 6: what a developer writes ----
  await slides.show(
    codeSlide(
      'What the application writes',
      'Program.cs',
      'builder.Services.AddGroundUpAuthPostgres(connectionString);\nbuilder.Services.AddGroundUpAuth(builder.Configuration);\nbuilder.Services.AddGroundUpAuthKeycloak();',
    ),
  );
  await d.scene(
    {
      on: slides,
      narration:
        'For the application, this is the auth module, its storage, and the Keycloak provider. ' +
        'Who may create enterprise organizations is a setting: only system admins by default, or, as here, anyone with a verified email. ' +
        'The realms, the addresses and the invitations come with GroundUp. Keycloak sits behind an interface, so another identity provider can take its place.',
    },
    async (run) => {
      await slides.caption('Three lines and one setting.');
      await slides.highlightSlide(2);
      await run.at(0.08);
      await slides.highlightSlide(1);
      await run.at(0.14);
      await slides.highlightSlide(3);
      await run.at(0.28);
      await slides.show(codeSlide('And one setting, at System level', 'Settings', 'auth.enterprise.creation = verified-users', 'plaintext'));
      await slides.highlightSlide(1);
      await run.at(0.7);
      await slides.caption('Keycloak behind an interface.');
      await slides.highlightSlide();
    },
  );

  // ---- Scene 7: where else it fits ----
  await slides.show(
    listSlide('Where it fits', [
      'Any product you sell to **companies**',
      'Small teams on the **shared sign-in**',
      'Companies with an IT department on **their own**, with their identity provider',
      '**In one deployment**',
    ]),
  );
  await d.scene(
    {
      on: slides,
      narration:
        'Use it in any product you sell to businesses: small teams on the shared sign-in, companies with an IT department on their own, with their own identity provider, in one deployment.',
    },
    async (run) => {
      await slides.caption('Standard and enterprise, side by side.');
      await run.at(0.5);
      await slides.highlightSlide('item-4');
    },
  );

  // ---- Scene 8: end card ----
  await slides.show(endSlide('connecting the company sign-in'));
  await d.scene({ on: slides, narration: "Next: connecting Acme's own sign-in.", tailMs: 1200 }, async () => {});

  const out = await d.finish();
  console.log(`Video: ${out}`);
  expect(HOST).toContain(SLUG);
});
