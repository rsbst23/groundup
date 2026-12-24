import { expect, test, type Page } from '@playwright/test';
import { openBrowser, signIn } from '../e2e/support/app';
import { ensureKeycloakUser } from '../e2e/support/keycloakAdmin';
import { sam, type TestUser } from '../e2e/support/users';
import { Director } from './lib/director';
import { confirmEmail, devEnv, realmOf, removeEnterpriseOrganization, setSystemSetting } from './lib/devStack';
import { codeSlide, columnsSlide, endSlide, listSlide, titleSlide } from './lib/slides';

/**
 * Video 3a, version 2 (`.kiro/specs/demo-videos/03a-v2-creating-an-enterprise-organization.md`): the same story as
 * version 1, told from Project Tracker's home page, with the transitions, the reasons and a slower code part.
 */

const olive: TestUser = { first: 'Olive', last: 'Owner', email: 'robertsbeck1979+owner@gmail.com', password: 'Owner123!Owner' };
const ada: TestUser = { first: 'Ada', last: 'Admin', email: 'robertsbeck1979+acme-admin@gmail.com', password: 'Corp123!Corp' };
const ORGANIZATION = 'Acme';
const SLUG = 'acme';

/** A Session page section (a Paper) by its heading. */
const section = (page: Page, heading: string) =>
  page.locator('.MuiPaper-root').filter({ has: page.getByRole('heading', { name: heading, exact: true }) });

test('03a-v2 Creating an enterprise organization', async ({ browser }) => {
  // ---- Off camera: a clean Acme, email for its realm, Olive's account ----
  await removeEnterpriseOrganization(SLUG);
  const smtpPassword = devEnv('KC_SMTP_PASSWORD');
  if (smtpPassword) {
    const admin = await openBrowser(browser, sam);
    await signIn(admin);
    await setSystemSetting(admin.page, 'auth.enterprise.smtp-password', smtpPassword);
    await admin.context.close();
  }
  await ensureKeycloakUser(olive);

  const d = new Director(browser, '03a-v2-creating-an-enterprise-organization');
  const slides = await d.actor('slides', false);
  const oliveBrowser = await d.actor('olive');
  const keycloak = await d.actor('keycloak');
  const adaBrowser = await d.actor('ada');

  await keycloak.page.goto('http://localhost:8080/admin/master/console/');
  await keycloak.page.locator('#username').fill('admin');
  await keycloak.page.locator('#password').fill('admin');
  await keycloak.page.locator('#kc-login, button[type=submit]').first().click();
  await expect(keycloak.page.getByRole('link', { name: 'Manage realms' })).toBeVisible();

  // =================== Part 1: the idea ===================
  await slides.show(titleSlide('Enterprise organizations', 'Part 1: creating one'));
  await d.scene({ on: slides, narration: 'GroundUp, enterprise organizations. Part one: creating one.', tailMs: 900 }, async () => {});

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
        'Most business software serves two kinds of customer. Small teams want to sign up and get going. ' +
        'Larger companies want their people to sign in with the work accounts they already have, from Microsoft Entra ID, Okta or Google Workspace, and they want to decide who gets in. ' +
        'GroundUp supports both, side by side. ' +
        'A standard organization uses the application\'s shared sign-in: people sign up once, then create organizations or are invited into them. ' +
        "An enterprise organization gets a sign-in realm of its own, with its own users, sessions and keys, and its own connection to the company's identity provider. " +
        'In most products, setting that up takes a support ticket and an engineer. In GroundUp, the customer does it.',
    },
    async (run) => {
      await run.at(0.36);
      await slides.highlightSlide('standard');
      await run.at(0.56);
      await slides.highlightSlide('enterprise');
      await run.at(0.84);
      await slides.caption('Standard: the shared realm. Enterprise: its own realm and identity providers.');
    },
  );

  await slides.show(
    listSlide('The demo', [
      '**Project Tracker:** a sample app built on GroundUp',
      '**Olive**, at Acme: creates the organization',
      '**Keycloak**, the sign-in service: a realm for Acme',
      "**Ada**, Acme's IT: its first admin",
    ]),
  );
  await d.scene(
    {
      on: slides,
      narration:
        "Let's see it working. We'll use Project Tracker, a sample application we built on top of GroundUp. " +
        "What you'll see comes from GroundUp, so any application built on it gets the same. " +
        "The story has three parts. Olive works at Acme, and sets up Acme's organization. " +
        "Keycloak, the sign-in service, gets a realm for Acme. And Ada, from Acme's IT team, becomes its first admin.",
    },
    async (run) => {
      await run.at(0.04);
      await slides.highlightSlide('item-1');
      await run.at(0.5);
      await slides.highlightSlide('item-2');
      await run.at(0.7);
      await slides.highlightSlide('item-3');
      await run.at(0.84);
      await slides.highlightSlide('item-4');
    },
  );

  // =================== Part 2: Olive creates Acme ===================
  const op = oliveBrowser.page;
  await op.goto('/');
  await expect(op.getByText('Not signed in')).toBeVisible();
  await d.scene(
    {
      on: oliveBrowser,
      narration:
        "This is Project Tracker's home page, on its shared address. Olive isn't signed in, so it offers two ways in: " +
        'sign in, or sign up, which can also create a standard organization right away. Olive already has an account, so she signs in.',
    },
    async (run) => {
      const main = op.getByRole('main');
      await run.at(0.3);
      await oliveBrowser.highlight(main.getByRole('button', { name: 'Sign in', exact: true }), main.getByRole('button', { name: 'Sign in and ask for my password' }));
      await run.at(0.5);
      await oliveBrowser.highlight(main.getByRole('heading', { name: 'Sign up' }), main.getByRole('button', { name: 'Sign up and create it' }));
      await run.at(0.82);
      await oliveBrowser.highlight();
      await oliveBrowser.click(main.getByRole('button', { name: 'Sign in and ask for my password' }));
      await op.waitForURL(/\/realms\/project-tracker\//);
    },
  );

  await d.scene(
    {
      on: oliveBrowser,
      narration:
        "Keycloak shows its sign-in page. Look at the address: realms, project tracker. That's the shared realm, where the accounts of every standard user live, Olive's included.",
    },
    async (run) => {
      await oliveBrowser.caption('The shared realm: /realms/project-tracker');
      await oliveBrowser.type(op.locator('#username'), olive.email);
      await oliveBrowser.type(op.locator('#password'), olive.password);
      await run.at(0.85);
      await oliveBrowser.click(op.locator('#kc-login'));
      await op.waitForURL(/localhost:5173\/session$/);
      await expect(op.getByRole('banner').getByRole('button', { name: 'Account', exact: true })).toBeVisible();
    },
  );

  const enterpriseSection = section(op, 'Create an enterprise organization');
  await d.scene(
    {
      on: oliveBrowser,
      narration:
        "Back in Project Tracker, Olive is signed in, but she doesn't belong to any organization yet. " +
        'Further down, the Session page offers two ways to create one. Create an organization makes a standard one, with Olive as its admin. ' +
        "Create an enterprise organization is what Acme needs. It's offered here because Project Tracker allows self service: anyone with a verified email may create one. " +
        'By default, GroundUp allows only system admins.',
    },
    async (run) => {
      await oliveBrowser.highlight(op.getByText(/do not belong to any organization/).first());
      await run.at(0.3);
      await oliveBrowser.highlight(section(op, 'Create an organization'));
      await run.at(0.5);
      await oliveBrowser.highlight(enterpriseSection);
      await oliveBrowser.caption('Standard or enterprise: the same page.');
    },
  );

  const dialog = op.getByRole('dialog', { name: 'New enterprise organization' });
  const notMember = dialog.getByText(/You do not become a member/);
  await d.scene(
    {
      on: oliveBrowser,
      narration:
        "Olive names it Acme. GroundUp suggests a slug, acme, which also gives Acme its own address. " +
        "Then she enters the email of the person who will run it: Ada, from Acme's IT team. " +
        'And notice what the dialog says: Olive will not become a member.',
    },
    async (run) => {
      await oliveBrowser.click(enterpriseSection.getByRole('button', { name: 'Create an enterprise organization' }));
      await oliveBrowser.type(dialog.getByLabel('Organization name'), ORGANIZATION);
      await expect(dialog.getByLabel('Slug')).toHaveValue(SLUG);
      await oliveBrowser.highlight(dialog.getByText(/Its address/));
      await run.at(0.4);
      await oliveBrowser.highlight();
      await oliveBrowser.type(dialog.getByLabel("First admin's email"), ada.email);
      await run.at(0.78);
      await oliveBrowser.highlight(notMember);
      await oliveBrowser.caption('Olive does not become a member.');
    },
  );

  let tenantId = '';
  await d.scene(
    {
      on: oliveBrowser,
      narration:
        "Why not? Because the members of an enterprise organization sign in through its own realm, and Olive's account lives in the shared one. " +
        "Acme's people will come from Acme's own sign-in, so the organization starts with an invitation for its first admin. " +
        'If Olive wanted to run it herself, she would enter her own email here. She clicks Create.',
    },
    async (run) => {
      await oliveBrowser.highlight(notMember);
      await oliveBrowser.caption('Members of an enterprise organization sign in through its realm.');
      await run.at(0.72);
      await oliveBrowser.highlight(dialog.getByLabel("First admin's email"));
      await run.at(0.9);
      await oliveBrowser.highlight();
      const created = op.waitForResponse((r) => r.request().method() === 'POST' && new URL(r.url()).pathname === '/api/organizations/enterprise');
      await oliveBrowser.click(dialog.getByRole('button', { name: 'Create', exact: true }));
      const response = await created;
      expect(response.status()).toBe(201);
      tenantId = ((await response.json()) as { data: { id: string } }).data.id;
    },
  );
  const realm = realmOf(tenantId);
  const link = dialog.getByLabel("First admin's link");
  await expect(link).toBeVisible();
  const firstAdminLink = await link.inputValue();

  const mine = op.getByRole('list', { name: 'Your enterprise organizations' }).getByRole('listitem').filter({ hasText: ORGANIZATION });
  await d.scene(
    {
      on: oliveBrowser,
      narration:
        'That one click did several things. GroundUp created a realm for Acme in Keycloak, registered Project Tracker as an application in it, and invited Ada by email. ' +
        'If any step had failed, the steps already done would have been undone, so nothing half built is left behind. ' +
        "The dialog shows Ada's link once, so Olive can also send it herself. " +
        'Acme now appears in Olive\'s list, waiting for its first admin. Until Ada joins, Olive can resend the invitation from here. ' +
        "That's all Olive has to do.",
    },
    async (run) => {
      await oliveBrowser.highlight(dialog.getByText(/created/).first());
      await oliveBrowser.caption('A realm, an app and an invitation, or nothing at all.');
      await run.at(0.5);
      await oliveBrowser.highlight(link);
      await run.at(0.62);
      await oliveBrowser.click(dialog.getByRole('button', { name: 'Done' }));
      await expect(mine).toContainText('Pending');
      await oliveBrowser.highlight(mine);
      await run.at(0.78);
      await oliveBrowser.caption('Until Ada joins, Olive can resend it.');
      await oliveBrowser.highlight(mine.getByRole('button', { name: 'First admin' }));
    },
  );

  // =================== Part 3: Keycloak ===================
  const kp = keycloak.page;
  await d.scene(
    {
      on: keycloak,
      narration:
        "Let's look at Keycloak. This series won't teach Keycloak itself. What matters here is its job: it's the service that signs people in for Project Tracker. " +
        'It keeps their accounts, passwords and sessions, and it connects to outside identity providers. Each realm is a separate world. ' +
        "Here's the shared realm, project tracker, and next to it, the new realm for Acme. " +
        "Inside Acme's realm, this is where Acme will connect its own identity provider, like Entra ID or Okta. That's part two. " +
        "And Acme's realm has no users yet. Its first will be Ada.",
    },
    async (run) => {
      await keycloak.caption('Keycloak: accounts, sessions and identity providers.');
      await keycloak.click(kp.getByRole('link', { name: 'Manage realms' }));
      const shared = kp.getByRole('row').filter({ has: kp.getByRole('link', { name: 'project-tracker', exact: true }) });
      const acme = kp.getByRole('row').filter({ hasText: realm });
      await expect(acme).toBeVisible();
      await run.at(0.4);
      await keycloak.highlight(shared);
      await run.at(0.47);
      await keycloak.highlight(acme);
      await run.at(0.56);
      await keycloak.highlight();
      await keycloak.click(kp.getByRole('link', { name: realm }));
      await keycloak.click(kp.getByRole('link', { name: 'Identity providers' }));
      await keycloak.caption("Where Acme's identity provider will go.");
      await keycloak.highlight(kp.getByText('User-defined:'), kp.getByText('Social:'));
      await run.at(0.86);
      await keycloak.highlight();
      await keycloak.caption(null);
      await keycloak.click(kp.getByRole('link', { name: 'Users', exact: true }));
    },
  );

  // =================== Part 4: Ada ===================
  const ap = adaBrowser.page;
  await ap.goto(firstAdminLink);
  const join = ap.getByText(/Join/).first();
  await expect(join).toBeVisible();
  await d.scene(
    {
      on: adaBrowser,
      narration:
        "Now, Ada. She runs IT at Acme, and her invitation email has just arrived. Her link opens on Acme's address, acme dot localhost, " +
        "and the page tells her what she's joining: Acme, as Tenant Admin, the organization's administrator.",
    },
    async (run) => {
      await adaBrowser.caption(`Acme's address: ${SLUG}.localhost:5173`);
      await run.at(0.55);
      await adaBrowser.highlight(join);
      await run.at(0.92);
      await adaBrowser.highlight();
      await adaBrowser.click(ap.getByRole('button', { name: 'Accept invitation' }));
      await ap.waitForURL(new RegExp(`/realms/${realm}/`));
    },
  );

  const joined = ap.getByText(`You joined ${ORGANIZATION}.`);
  await d.scene(
    {
      on: adaBrowser,
      narration:
        "This sign-in page says Acme. It's Acme's own realm, not the shared one Olive used. " +
        'Ada has no account there yet, so she registers one, with a password and her name. ' +
        "Acme's realm sends its own verification email, and Ada confirms it.",
    },
    async (run) => {
      await adaBrowser.caption("Acme's own realm, not the shared one.");
      await adaBrowser.highlight(ap.locator('#kc-header-wrapper, #kc-header, h1').first());
      await run.at(0.3);
      await adaBrowser.highlight();
      await adaBrowser.type(ap.locator('#password'), ada.password);
      await adaBrowser.type(ap.locator('#password-confirm'), ada.password);
      if ((await ap.locator('#email').inputValue()) === '') {
        await adaBrowser.type(ap.locator('#email'), ada.email);
      }
      await adaBrowser.type(ap.locator('#firstName'), ada.first);
      await adaBrowser.type(ap.locator('#lastName'), ada.last);
      await adaBrowser.click(ap.locator('input[type=submit], button[type=submit]').first());
      await expect(ap.getByText(/verify|verification|email/i).first()).toBeVisible();
      await adaBrowser.pause(1500);
      await run.cut(async () => {
        await confirmEmail(realm, ada.email);
        await ap.reload();
        await expect(joined).toBeVisible();
      });
      await adaBrowser.highlight(joined);
    },
  );

  const gear = ap.getByRole('banner').getByRole('button', { name: 'Administration' });
  await d.scene(
    {
      on: adaBrowser,
      narration:
        'Ada is in. She is Acme\'s first member, and its administrator. As she joined, GroundUp closed registration in Acme\'s realm. ' +
        "From now on nobody can simply register there: Acme's people will come in through Acme's own identity provider. " +
        'As Tenant Admin, Ada runs Acme from this menu: its members and invitations, its roles and policies, its settings, and its sign-in.',
    },
    async (run) => {
      await adaBrowser.highlight(joined);
      await run.at(0.2);
      await adaBrowser.caption('Registration closes after the first admin.');
      // The overlay outlives an in-app navigation: clear the box before the page changes under it
      await adaBrowser.highlight();
      await adaBrowser.click(ap.getByRole('banner').getByRole('link', { name: 'Project Tracker' }));
      await expect(ap.getByRole('banner').getByText(ORGANIZATION, { exact: true })).toBeVisible();
      await run.at(0.62);
      await adaBrowser.click(gear);
      // The menu grows open: measure its items once it has settled
      await adaBrowser.pause(500);
      await adaBrowser.caption('Ada runs Acme from here.');
      const item = (name: string) => ap.getByRole('menuitem', { name, exact: true });
      await adaBrowser.highlight(item('Members'), item('Invitations'));
      await run.at(0.78);
      await adaBrowser.highlight(item('Roles'), item('Policies'));
      await run.at(0.86);
      await adaBrowser.highlight(item('Settings'));
      await run.at(0.93);
      await adaBrowser.highlight(item('Sign-in'));
    },
  );

  await d.scene(
    {
      on: adaBrowser,
      narration:
        "On the Sign-in page, Ada chooses who can join: anyone Acme's own sign-in lets through, or invited people only. " +
        "And from here she opens the realm's console, where she connects Acme's identity provider. " +
        'Her password account stays her way in, if the company sign-in is ever down.',
    },
    async (run) => {
      await adaBrowser.click(ap.getByRole('menuitem', { name: 'Sign-in', exact: true }));
      await expect(ap.getByRole('heading', { name: `Sign-in for ${ORGANIZATION}` })).toBeVisible();
      await adaBrowser.caption('Who can join, and the way to the identity provider.');
      await adaBrowser.highlight(ap.getByText(/Anyone the company sign-in lets in/), ap.getByText('Invited people only'));
      await run.at(0.5);
      await adaBrowser.highlight(ap.getByRole('link', { name: "Open the realm's console" }));
    },
  );

  // Off camera: Acme's Users page, loaded again (it was left empty in part 3, and its own link does not reload it)
  await kp.goto(`http://localhost:8080/admin/master/console/#/${realm}/users`);
  await kp.reload();
  const row = kp.getByRole('row').filter({ hasText: ada.email });
  await expect(row).toBeVisible();
  await d.scene(
    { on: keycloak, narration: "Back in Keycloak, Acme's realm now has one user, Ada. And in its login settings, user registration is off." },
    async (run) => {
      await keycloak.caption('One user, and registration off.');
      await keycloak.highlight(row);
      await run.at(0.45);
      await keycloak.click(kp.getByRole('link', { name: 'Realm settings' }));
      await keycloak.click(kp.getByRole('tab', { name: 'Login' }));
      await keycloak.highlight(kp.getByText('User registration', { exact: true }).last());
    },
  );

  await op.reload();
  await expect(mine).toContainText('has joined');
  await d.scene(
    {
      on: oliveBrowser,
      narration: "On Olive's side, Acme shows that its first admin has joined. From here, Acme's own admins run it, and Olive's part is done.",
    },
    async () => {
      await oliveBrowser.caption("Acme's admins take it from here.");
      await oliveBrowser.highlight(mine);
    },
  );

  // =================== Part 5: under the hood ===================
  await slides.show(titleSlide('Under the hood', 'What it takes to build this on GroundUp'));
  await d.scene(
    {
      on: slides,
      narration: "That's the demo. Now let's look under the hood: what a developer writes to get all of this, and what GroundUp does for them.",
      tailMs: 900,
    },
    async () => {},
  );

  await slides.show(
    codeSlide(
      'Three lines in Program.cs',
      'Program.cs',
      'builder.Services.AddGroundUpAuthPostgres(connectionString);\nbuilder.Services.AddGroundUpAuth(builder.Configuration);\nbuilder.Services.AddGroundUpAuthKeycloak();',
    ),
  );
  await d.scene(
    {
      on: slides,
      narration:
        "In Program.cs, Project Tracker adds GroundUp's auth module with three lines. " +
        "The first adds its storage: the tables for users, organizations, memberships and invitations, in the application's own Postgres database. " +
        'The second adds the auth services: sign-up and sign-in, invitations, roles and permissions, and enterprise organizations. ' +
        'The third plugs in Keycloak as the identity provider: the code that creates realms and app clients.',
    },
    async (run) => {
      await slides.caption('Three lines in Program.cs.');
      await run.at(0.16);
      await slides.highlightSlide(1);
      await run.at(0.5);
      await slides.highlightSlide(2);
      await run.at(0.78);
      await slides.highlightSlide(3);
    },
  );

  await slides.show(
    codeSlide(
      'Settings, not code',
      "System settings (GroundUp's defaults)",
      [
        'auth.enterprise.creation            = system-admins',
        'auth.enterprise.max-organizations   = 50',
        'auth.enterprise.max-per-creator     = 1',
        'auth.enterprise.password-min-length = 15',
        'auth.enterprise.smtp-password       = (secret)',
      ].join('\n'),
      'plaintext',
    ),
  );
  await d.scene(
    {
      on: slides,
      narration:
        "What the feature allows is set in GroundUp's settings, stored in the database and changed at run time, without a redeploy. " +
        'Who may create enterprise organizations: only system admins by default. Project Tracker sets it to verified users, which is why Olive could. ' +
        'How many the deployment holds, and how many one person may create. The minimum password length in the new realms. ' +
        "And the mail server's password, kept as a secret, so new realms can send email.",
    },
    async (run) => {
      await slides.caption('Settings, changed at run time.');
      await run.at(0.22);
      await slides.highlightSlide(1);
      await run.at(0.53);
      await slides.highlightSlide(2, 3);
      await run.at(0.7);
      await slides.highlightSlide(4);
      await run.at(0.82);
      await slides.highlightSlide(5);
    },
  );

  await slides.show(
    listSlide('What one Create does', [
      '**Checks** who is asking, the limits and the slug',
      'Writes the organization, as **provisioning**',
      'Creates the **realm**, with secure defaults',
      'Registers the **app client** in it',
      "Writes the **first admin's invitation**",
      'Marks it **active**, then sends the email',
    ]),
  );
  await d.scene(
    {
      on: slides,
      narration:
        "Here's what that one Create does, in the service layer. It checks who is asking, the limits, and the slug. " +
        'It writes the organization, marked as provisioning. It creates the realm with secure defaults, then registers the application in it. ' +
        "It writes the first admin's invitation, marks the organization active, and only then sends the email. " +
        'Each step records how to undo itself: if registering the app fails, the realm and the organization are removed again, and no email is ever sent.',
    },
    async (run) => {
      await run.at(0.1);
      await slides.highlightSlide('item-1');
      await run.at(0.22);
      await slides.highlightSlide('item-2');
      await run.at(0.31);
      await slides.highlightSlide('item-3');
      await run.at(0.39);
      await slides.highlightSlide('item-4');
      await run.at(0.47);
      await slides.highlightSlide('item-5');
      await run.at(0.55);
      await slides.highlightSlide('item-6');
      await run.at(0.68);
      await slides.caption('Every step can be undone.');
      await slides.highlightSlide('item-4', 'item-3', 'item-2');
    },
  );

  await slides.show(
    codeSlide(
      'A service you can call',
      'Your code (IEnterpriseOrganizationService)',
      [
        'var result = await enterpriseOrganizations.CreateAsync(',
        '    new CreateEnterpriseOrganizationDto("Acme", "acme", "ada@acme.example"));',
        '',
        'if (!result.Success)',
        '{',
        '    // 403 EMAIL_NOT_VERIFIED, 409 SLUG_COLLISION,',
        '    // 422 ENTERPRISE_LIMIT_REACHED, ...',
        '    return result;',
        '}',
      ].join('\n'),
    ),
  );
  await d.scene(
    {
      on: slides,
      narration:
        'All of this lives in a service, I Enterprise Organization Service, not in a controller. ' +
        "Project Tracker's web app reaches it through GroundUp's API, but your own code can call it directly, as an SDK, with exactly the same checks. " +
        "It returns an Operation Result: on success, the organization and the first admin's link. " +
        'Otherwise a status and an error code, like email not verified, slug collision, or limit reached, so the caller knows exactly what went wrong.',
    },
    async (run) => {
      await slides.caption('The same service from the API or your own code.');
      await run.at(0.1);
      await slides.highlightSlide(1, 2);
      await run.at(0.55);
      await slides.highlightSlide(4);
      await run.at(0.72);
      await slides.highlightSlide(6, 7);
    },
  );

  await slides.show(
    codeSlide(
      'Keycloak behind an interface',
      'IIdentityProviderProvisioner (abridged)',
      [
        'public interface IIdentityProviderProvisioner',
        '{',
        '    Task<OperationResult> CreateRealmAsync(EnterpriseRealmSpec spec);',
        '    Task<OperationResult> CreateAppClientAsync(string realm, AppClientSpec spec);',
        '    Task<OperationResult> SetRegistrationAllowedAsync(string realm, bool allowed);',
        '    Task<OperationResult> DeleteRealmAsync(string realm);',
        '}',
      ].join('\n'),
    ),
  );
  await d.scene(
    {
      on: slides,
      narration:
        'Keycloak itself sits behind interfaces like this one. The service asks for a realm, an app client, or registration closed, and the Keycloak package carries it out. ' +
        "Another identity provider can take Keycloak's place by implementing the same interfaces, without changing the service.",
    },
    async (run) => {
      await slides.caption('Keycloak behind an interface.');
      await run.at(0.2);
      await slides.highlightSlide(3);
      await run.at(0.3);
      await slides.highlightSlide(4);
      await run.at(0.38);
      await slides.highlightSlide(5);
      await run.at(0.65);
      await slides.highlightSlide(1);
    },
  );

  // =================== Part 6: the close ===================
  await slides.show(
    listSlide('Where it fits', [
      'Any product you sell to **companies**',
      'Small teams on the **shared sign-in**',
      'Companies with an IT department on **their own realm**, with their identity provider',
      '**In one deployment**',
    ]),
  );
  await d.scene(
    {
      on: slides,
      narration:
        'Use this in any product you sell to businesses. Small teams sign up on the shared sign-in and get going in a minute. ' +
        'Companies with an IT department get a realm of their own and connect their own identity provider, without filing a ticket. All in one deployment.',
    },
    async (run) => {
      await slides.caption('Standard and enterprise, side by side.');
      await run.at(0.22);
      await slides.highlightSlide('item-2');
      await run.at(0.5);
      await slides.highlightSlide('item-3');
      await run.at(0.88);
      await slides.highlightSlide('item-4');
    },
  );

  await slides.show(endSlide('connecting the company sign-in'));
  await d.scene(
    { on: slides, narration: "Next, in part two: Ada connects Acme's identity provider, and Acme's people sign in with their work accounts.", tailMs: 1200 },
    async () => {},
  );

  const out = await d.finish();
  console.log(`Video: ${out}`);
});
