# Video 3a: Creating an enterprise organization (pilot, GU-161)

About 2 minutes, 300 words of narration. Voices: en-US-AndrewNeural for the narrator. **Narration** is read by the
voice; **Screen** is what the recording shows; **Caption** is the line drawn at the bottom of the screen.

The recording shows no browser address bar, so an **address strip** is drawn at the top of the page where the address
matters (the shared address, then the organization's own).

**Before recording, off camera:** the organization `Acme` and its realm from an earlier recording are removed, so the
name and the address `acme.localhost:5173` are free; Olive exists with a verified email (`dev-setup.ps1`); the secret
System setting `auth.enterprise.smtp-password` holds the SMTP password from `apps/ProjectTracker/.env`, so Acme's realm
can send email like the shared one (a new realm copies the shared realm's email settings, but Keycloak never hands out
the password).

---

### Scene 1: Title (5 s)
**Screen:** title card: *GroundUp · Enterprise organizations* / *Part 1: creating one, with no staff involved*.
**Narration:** "GroundUp, enterprise organizations. Part one: creating one."

### Scene 2: Standard and enterprise (30 s)
**Screen:** a slide with two columns.
*Standard*: the shared sign-in, one realm for every standard organization · people sign up, then create or join
organizations · a shared address, or one of its own.
*Enterprise*: its own realm, with its own users, sessions and keys · its own identity providers (Entra ID, Okta, Google
Workspace) · people sign in with their work account.
The difference is the realm, not the address: a standard organization can have its own address too (TESTING.md Part
11.5) and still sign in through the shared realm. Only a realm of its own lets a company connect its identity provider.
**Narration:** "A GroundUp application has two kinds of organization. A standard one uses the shared sign-in: people
sign up once, then create organizations or join them. An enterprise one gets a sign-in realm of its own, separate from
everyone else's. So the company can connect its own identity provider, like Entra ID or Okta, and its people sign in
with their work accounts. In most products, setting that up takes a support ticket and an engineer. In GroundUp, the
customer does it."
**Caption:** Standard: the shared realm. Enterprise: its own realm and identity providers.

### Scene 3: Olive creates the organization (35 s)
**Screen:** Olive's browser on the Session page (address strip `localhost:5173`). **Create an enterprise
organization**: the name `Acme`, the slug filling in and "Its address: acme.localhost:5173" (highlighted), the first
admin's email, **Create**. The result: "created", the first admin's link (highlighted), **Done**. Under **Your
enterprise organizations**: *First admin: Pending*.
**Narration:** "Olive works for Acme. She signs in on the shared address and creates Acme's enterprise organization.
She names it, GroundUp suggests its address, and she names the person who will run it. Behind that one click,
GroundUp creates a new sign-in realm in Keycloak, registers the app in it, and invites the first admin. If any step
fails, everything is undone. Olive is not a member: she only set it up."
**Captions:** Self-service: no staff involved. / A realm, an app client and an invitation, or nothing at all.

### Scene 4: Its own realm (10 s)
**Screen:** the Keycloak admin console, the realm list: Acme's realm highlighted beside the shared `project-tracker`
realm.
**Narration:** "In Keycloak, Acme now has a realm of its own: its own users, passwords, sessions and signing keys."
**Caption:** One realm per enterprise organization.

### Scene 5: Ada, the first admin (35 s)
**Screen:** a second browser, Ada's. She opens the link: the address strip shows `acme.localhost:5173/invite/…`
(highlighted). "Join **Acme** as **Tenant Admin**", **Accept invitation**. Keycloak's **Register** page titled
*Acme* (highlighted): she registers. Keycloak's **Email verification** page: "an email was sent". Cut (the recording
confirms the email off camera). "You joined Acme." Then her Session page: Tenant Admin.
**Narration:** "Ada runs IT at Acme. Her link opens on Acme's address, and she registers in Acme's realm, not in
the shared one. Acme's realm sends her its own verification email. Now she is Acme's admin, and GroundUp closes
registration in the realm: from here on, Acme's people come from Acme's own sign-in system. That is part two."
**Captions:** Acme's address. / Acme's own realm, not the shared one. / Registration closes after the first admin.

### Scene 6: What a developer writes (25 s)
**Screen:** code slides, each line highlighted as it is read.
1. `Program.cs`:
   ```csharp
   builder.Services.AddGroundUpAuthPostgres(connectionString);
   builder.Services.AddGroundUpAuth(builder.Configuration);
   builder.Services.AddGroundUpAuthKeycloak();
   ```
2. A setting, at System level:
   ```
   auth.enterprise.creation = verified-users
   ```
**Narration:** "For the application, this is the auth module, its storage, and the Keycloak provider. Who may create
enterprise organizations is a setting: only system admins by default, or, as here, anyone with a verified email. The
realms, the addresses and the invitations come with GroundUp. Keycloak sits behind an interface, so another identity
provider can take its place."
**Captions:** Three lines and one setting. / Keycloak behind an interface.

### Scene 7: Where else it fits (10 s)
**Screen:** a slide: *Any product you sell to companies* · *small teams on the shared sign-in* · *companies with an
IT department on their own, with their identity provider* · *in one deployment*.
**Narration:** "Use it in any product you sell to businesses: small teams on the shared sign-in, companies with an IT
department on their own, with their own identity provider, in one deployment."
**Caption:** Standard and enterprise, side by side.

### Scene 8: End card (5 s)
**Screen:** *GroundUp: building blocks for enterprise software* / *Next: connecting the company sign-in*.
**Narration:** "Next: connecting Acme's own sign-in."
