# Video 3a, version 2: Creating an enterprise organization (pilot, GU-161)

The second version of 3a, after Rob's review of the first (`03a-creating-an-enterprise-organization.md`, kept). About
5 minutes. What changed: the video says it uses Project Tracker, starts from its home page and shows how each page is
reached, tells a story with a transition between people, says what Keycloak is for here (without teaching it),
explains why Olive is not a member and why Ada matters, and has a standard segue into a slower code part, one idea per
slide.

Voice: en-US-AndrewNeural. **Screen** is what the recording shows; **Narration** is read; **Caption** is drawn at the
bottom. App browsers have an address bar drawn above them.

**Before recording, off camera:** the earlier Acme and its realm are removed; Olive exists with a verified email; the
secret System setting `auth.enterprise.smtp-password` holds the SMTP password from `apps/ProjectTracker/.env`; the
Keycloak console is signed in as the dev admin.

---

## Part 1: the idea

### 1. Title
**Screen:** *Enterprise organizations* / *Part 1: creating one*.
**Narration:** "GroundUp, enterprise organizations. Part one: creating one."

### 2. Two kinds of customer
**Screen:** two columns. *Standard*: the shared sign-in, one realm for every standard organization · people sign up,
then create or join organizations · a shared address, or one of its own. *Enterprise*: its own realm, its own users,
sessions and keys · its own identity providers (Entra ID, Okta, Google Workspace) · people sign in with their work
account.
**Narration:** "Most business software serves two kinds of customer. Small teams want to sign up and get going. Larger
companies want their people to sign in with the work accounts they already have, from Microsoft Entra ID, Okta or
Google Workspace, and they want to decide who gets in. GroundUp supports both, side by side. A standard organization
uses the application's shared sign-in: people sign up once, then create organizations or are invited into them. An
enterprise organization gets a sign-in realm of its own, with its own users, sessions and keys, and its own connection
to the company's identity provider. In most products, setting that up takes a support ticket and an engineer. In
GroundUp, the customer does it."
**Caption:** Standard: the shared realm. Enterprise: its own realm and identity providers.

### 3. Into the demo
**Screen:** *The demo* · *Project Tracker: a sample app built on GroundUp* · *Olive, at Acme: creates the
organization* · *Keycloak, the sign-in service: a realm for Acme* · *Ada, Acme's IT: its first admin*. Each line
highlighted as it is named.
**Narration:** "Let's see it working. We'll use Project Tracker, a sample application we built on top of GroundUp.
What you'll see comes from GroundUp, so any application built on it gets the same. The story has three parts. Olive
works at Acme, and sets up Acme's organization. Keycloak, the sign-in service, gets a realm for Acme. And Ada, from
Acme's IT team, becomes its first admin."

## Part 2: Olive creates Acme

### 4. The home page
**Screen:** Olive's browser opens `localhost:5173`; it lands on the Session page, signed out. Highlights: the sign-in
buttons, then the Sign up section. She clicks **Sign in and ask for my password**.
**Narration:** "This is Project Tracker's home page, on its shared address. Olive isn't signed in, so it offers two
ways in: sign in, or sign up, which can also create a standard organization right away. Olive already has an account,
so she signs in."

### 5. The shared realm's sign-in
**Screen:** Keycloak's sign-in page, address `localhost:8080/realms/project-tracker/…`. She types her email and
password.
**Narration:** "Keycloak shows its sign-in page. Look at the address: realms, project tracker. That's the shared realm,
where the accounts of every standard user live, Olive's included."
**Caption:** The shared realm: /realms/project-tracker

### 6. Two ways to create an organization
**Screen:** the Session page, signed in: "You do not belong to any organization yet". Highlights: **Create an
organization**, then **Create an enterprise organization**.
**Narration:** "Back in Project Tracker, Olive is signed in, but she doesn't belong to any organization yet. Further
down, the Session page offers two ways to create one. Create an organization makes a standard one, with Olive as its
admin. Create an enterprise organization is what Acme needs. It's offered here because Project Tracker allows self
service: anyone with a verified email may create one. By default, GroundUp allows only system admins."
**Caption:** Standard or enterprise: the same page.

### 7. Naming it
**Screen:** **Create an enterprise organization**: the dialog. She types `Acme`; the slug fills in; "Its address:
acme.localhost:5173" highlighted; Ada's email typed; the dialog's text highlighted ("You do not become a member").
**Narration:** "Olive names it Acme. GroundUp suggests a slug, acme, which also gives Acme its own address. Then she
enters the email of the person who will run it: Ada, from Acme's IT team. And notice what the dialog says: Olive will
not become a member."
**Caption:** Olive does not become a member.

### 8. Why Olive is not a member
**Screen:** the dialog stays; the text stays highlighted; she clicks **Create**.
**Narration:** "Why not? Because the members of an enterprise organization sign in through its own realm, and Olive's
account lives in the shared one. Acme's people will come from Acme's own sign-in, so the organization starts with an
invitation for its first admin. If Olive wanted to run it herself, she would enter her own email here. She clicks
Create."
**Caption:** Members of an enterprise organization sign in through its realm.

### 9. One click
**Screen:** the result: "created", the first admin's link highlighted, **Done**; then the list **Your enterprise
organizations**: Acme, "First admin …: Pending", and its **First admin** button highlighted.
**Narration:** "That one click did several things. GroundUp created a realm for Acme in Keycloak, registered Project
Tracker as an application in it, and invited Ada by email. If any step had failed, the steps already done would have
been undone, so nothing half built is left behind. The dialog shows Ada's link once, so Olive can also send it herself.
Acme now appears in Olive's list, waiting for its first admin. Until Ada joins, Olive can resend the invitation from
here. That's all Olive has to do."
**Captions:** A realm, an app and an invitation, or nothing at all. / Until Ada joins, Olive can resend it.

## Part 3: Keycloak

### 10. Acme's realm
**Screen:** the Keycloak admin console, **Manage realms**: the shared `project-tracker` row, then Acme's row
highlighted. Acme's realm: **Identity providers** (empty, the provider cards), then **Users** (none).
**Narration:** "Let's look at Keycloak. This series won't teach Keycloak itself. What matters here is its job: it's the
service that signs people in for Project Tracker. It keeps their accounts, passwords and sessions, and it connects to
outside identity providers. Each realm is a separate world. Here's the shared realm, project tracker, and next to it,
the new realm for Acme. Inside Acme's realm, this is where Acme will connect its own identity provider, like Entra ID
or Okta. That's part two. And Acme's realm has no users yet. Its first will be Ada."
**Captions:** Keycloak: accounts, sessions and identity providers. / Where Acme's identity provider will go.

## Part 4: Ada, Acme's first admin

### 11. The invitation
**Screen:** Ada's browser opens her link: the address `acme.localhost:5173/invite/…`; "Join **Acme** as **Tenant
Admin**" highlighted; **Accept invitation**.
**Narration:** "Now, Ada. She runs IT at Acme, and her invitation email has just arrived. Her link opens on Acme's
address, acme dot localhost, and the page tells her what she's joining: Acme, as Tenant Admin, the organization's
administrator."
**Caption:** Acme's address: acme.localhost:5173

### 12. Registering in Acme's realm
**Screen:** Keycloak's **Register** page titled *ACME* (highlighted), address `/realms/org-…`; she fills in a password
and her name, **Register**; "verify your email"; cut; "You joined Acme."
**Narration:** "This sign-in page says Acme. It's Acme's own realm, not the shared one Olive used. Ada has no account
there yet, so she registers one, with a password and her name. Acme's realm sends its own verification email, and Ada
confirms it."
**Captions:** Acme's own realm, not the shared one.

### 13. Why Ada matters
**Screen:** "You joined Acme." highlighted; she clicks **Project Tracker** in the top bar: Acme's home, *Acme* in the
top bar. She opens the gear: the **Organization: Acme** section highlighted (Members, Invitations, Sign-in, Roles,
Policies, Settings).
**Narration:** "Ada is in. She is Acme's first member, and its administrator. As she joined, GroundUp closed
registration in Acme's realm. From now on nobody can simply register there: Acme's people will come in through Acme's
own identity provider. As Tenant Admin, Ada runs Acme from this menu: its members and invitations, its roles and
policies, its settings, and its sign-in."
**Captions:** Registration closes after the first admin. / Ada runs Acme from here.

### 14. Acme's sign-in page
**Screen:** **Sign-in**: "Sign-in for Acme". Highlights: **Who can join at their first sign-in**, then **Open the
realm's console**.
**Narration:** "On the Sign-in page, Ada chooses who can join: anyone Acme's own sign-in lets through, or invited
people only. And from here she opens the realm's console, where she connects Acme's identity provider. Her password
account stays her way in, if the company sign-in is ever down."
**Caption:** Who can join, and the way to the identity provider.

### 15. Registration is closed
**Screen:** back in the Keycloak console: Acme's realm, **Users**: Ada highlighted; **Realm settings** › **Login**:
**User registration** Off highlighted.
**Narration:** "Back in Keycloak, Acme's realm now has one user, Ada. And in its login settings, user registration is
off."
**Caption:** One user, and registration off.

### 16. Olive's part is done
**Screen:** Olive's browser, reloaded: "Its first admin, … has joined. Its admins invite everyone else." highlighted;
the **First admin** button is gone.
**Narration:** "On Olive's side, Acme shows that its first admin has joined. From here, Acme's own admins run it, and
Olive's part is done."
**Caption:** Acme's admins take it from here.

## Part 5: under the hood

### 17. The segue
**Screen:** *Under the hood* / *What it takes to build this on GroundUp*.
**Narration:** "That's the demo. Now let's look under the hood: what a developer writes to get all of this, and what
GroundUp does for them."

### 18. Three lines in Program.cs
**Screen:** `Program.cs`, each line highlighted as it is explained:
```csharp
builder.Services.AddGroundUpAuthPostgres(connectionString);
builder.Services.AddGroundUpAuth(builder.Configuration);
builder.Services.AddGroundUpAuthKeycloak();
```
**Narration:** "In Program.cs, Project Tracker adds GroundUp's auth module with three lines. The first adds its
storage: the tables for users, organizations, memberships and invitations, in the application's own Postgres
database. The second adds the auth services: sign-up and sign-in, invitations, roles and permissions, and enterprise
organizations. The third plugs in Keycloak as the identity provider: the code that creates realms and app clients."
**Caption:** Three lines in Program.cs.

### 19. Settings, not code
**Screen:** *System settings (GroundUp's defaults)*:
```
auth.enterprise.creation            = system-admins
auth.enterprise.max-organizations   = 50
auth.enterprise.max-per-creator     = 1
auth.enterprise.password-min-length = 15
auth.enterprise.smtp-password       = (secret)
```
**Narration:** "What the feature allows is set in GroundUp's settings, stored in the database and changed at run time,
without a redeploy. Who may create enterprise organizations: only system admins by default. Project Tracker sets it to
verified users, which is why Olive could. How many the deployment holds, and how many one person may create. The
minimum password length in the new realms. And the mail server's password, kept as a secret, so new realms can send
email."
**Caption:** Settings, changed at run time.

### 20. What one Create does
**Screen:** *What one Create does*, each step highlighted as it is read: 1. Checks who is asking, the limits and the
slug · 2. Writes the organization, as provisioning · 3. Creates the realm, with secure defaults · 4. Registers the app
client in it · 5. Writes the first admin's invitation · 6. Marks it active, then sends the email.
**Narration:** "Here's what that one Create does, in the service layer. It checks who is asking, the limits, and the
slug. It writes the organization, marked as provisioning. It creates the realm with secure defaults, then registers
the application in it. It writes the first admin's invitation, marks the organization active, and only then sends the
email. Each step records how to undo itself: if registering the app fails, the realm and the organization are removed
again, and no email is ever sent."
**Caption:** Every step can be undone.

### 21. A service you can call
**Screen:** *Your code*, `IEnterpriseOrganizationService`:
```csharp
var result = await enterpriseOrganizations.CreateAsync(
    new CreateEnterpriseOrganizationDto("Acme", "acme", "ada@acme.example"));

if (!result.Success)
{
    // 403 EMAIL_NOT_VERIFIED, 409 SLUG_COLLISION,
    // 422 ENTERPRISE_LIMIT_REACHED, ...
    return result;
}
```
**Narration:** "All of this lives in a service, IEnterpriseOrganizationService, not in a controller. Project Tracker's
web app reaches it through GroundUp's API, but your own code can call it directly, as an SDK, with exactly the same
checks. It returns an OperationResult: on success, the organization and the first admin's link. Otherwise a status and
an error code, like email not verified, slug collision, or limit reached, so the caller knows exactly what went
wrong."
**Caption:** The same service from the API or your own code.

### 22. Keycloak behind an interface
**Screen:** `IIdentityProviderProvisioner` (abridged):
```csharp
public interface IIdentityProviderProvisioner
{
    Task<OperationResult> CreateRealmAsync(EnterpriseRealmSpec spec);
    Task<OperationResult> CreateAppClientAsync(string realm, AppClientSpec spec);
    Task<OperationResult> SetRegistrationAllowedAsync(string realm, bool allowed);
    Task<OperationResult> DeleteRealmAsync(string realm);
}
```
**Narration:** "Keycloak itself sits behind interfaces like this one. The service asks for a realm, an app client, or
registration closed, and the Keycloak package carries it out. Another identity provider can take Keycloak's place by
implementing the same interfaces, without changing the service."
**Caption:** Keycloak behind an interface.

## Part 6: the close

### 23. Where it fits
**Screen:** *Where it fits*: any product you sell to companies · small teams on the shared sign-in · companies with an
IT department on their own realm, with their identity provider · in one deployment.
**Narration:** "Use this in any product you sell to businesses. Small teams sign up on the shared sign-in and get
going in a minute. Companies with an IT department get a realm of their own and connect their own identity provider,
without filing a ticket. All in one deployment."
**Caption:** Standard and enterprise, side by side.

### 24. End card
**Screen:** *Building blocks for enterprise software* / *Next: connecting the company sign-in*.
**Narration:** "Next, in part two: Ada connects Acme's identity provider, and Acme's people sign in with their work
accounts."
