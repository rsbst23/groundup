# Video 3b: Connecting the company sign-in (pilot, GU-161)

About 2 minutes, 300 words of narration. Voices: en-US-AndrewNeural for the narrator. Follows 3a: the organization
`Acme`, its realm and its first admin Ada exist.

**Before recording, off camera:** the Corp accounts exist (`corp-idp`, the pretend company sign-in system of the dev
stack: Ana, Leo); Leo is enabled.

---

### Scene 1: Title (5 s)
**Screen:** title card: *GroundUp · Enterprise organizations* / *Part 2: the company's own sign-in*.
**Narration:** "GroundUp, enterprise organizations. Part two: the company's own sign-in."

### Scene 2: The problem (20 s)
**Screen:** a slide: *Companies want:* · *their staff to sign in with their work accounts* · *one place to remove a
leaver* · *control over who may join*.
**Narration:** "A company that buys your product wants its staff to sign in with their work accounts, wants one place
to remove someone who leaves, and wants to decide who may join. That is single sign-on, and in GroundUp the company's
admin sets it up."
**Caption:** Single sign-on, set up by the customer.

### Scene 3: Ada connects Corp (40 s)
**Screen:** Ada's browser on Acme's address (address strip `acme.localhost:5173`). Gear › **Sign-in**: "Anyone the
company sign-in lets in" chosen. **Open the realm's console**: the console as Ada, with a short menu (highlighted:
Identity providers; no Clients, no Users). **Identity providers** › OpenID Connect: the form filled quickly (alias
`corp`, the discovery address, the client id and secret), **Add**. Back in the app: **Company sign-in** `corp`,
**Save**: "Saved."
**Narration:** "Ada connects Acme's sign-in system. Corp stands in for Entra ID or Okta here. GroundUp gives her the
realm's console with just enough rights to add an identity provider, and nothing else. She adds Corp, then names it as
Acme's company sign-in. She also chooses who may join: anyone Corp lets in, or invited people only."
**Captions:** A Tenant Admin may connect identity providers, and nothing else. / Who may join: anyone the company
lets in, or invited people only.

### Scene 4: Ana signs in with her work account (30 s)
**Screen:** a third browser, Ana's, on Acme's address. **Sign in** goes straight to Corp's page (highlighted:
"Corp"). She signs in as `ana`. Back in the app: signed in to Acme; her Session page shows the role Member
(highlighted).
**Narration:** "Ana works at Acme. Nobody invited her, and she never registered. She opens Acme's address, signs in
with her work account, and she is in, with the organization's default role."
**Captions:** No invitation, no registration: the work account is enough. / The default role for new members.

### Scene 5: Leo leaves the company (20 s)
**Screen:** the Keycloak console as Corp's administrator: Leo's account switched off. Leo's browser on Acme's address:
**Sign in**, Corp's page: "Account is disabled".
**Narration:** "When Leo leaves, Corp disables his account, and he can no longer sign in to Acme. Nobody had to
remember your application."
**Caption:** A leaver is removed in one place: the company's sign-in.

### Scene 6: What a developer writes (25 s)
**Screen:** a slide with the sequence diagram *Signing In on the Organization's Address* (from `docs/auth-flows.md`),
its branches highlighted as they are read: Active, Removed, Pending invitation, Open, Invited people only.
**Narration:** "The application writes nothing more. GroundUp's sign-in callback knows which organization the address
names and which realm the person came through, and applies the join rules: a member is let in, a removed member is
refused, an invitation is accepted, and the open or invited-only policy decides the rest. Every flow is drawn in the
documentation, with the tests that prove it."
**Captions:** The join rules come with GroundUp. / Every flow documented and tested.

### Scene 7: Where else it fits (10 s)
**Screen:** a slide: *Entra ID · Okta · Google Workspace · any OpenID Connect or SAML provider*.
**Narration:** "Whatever your customers use, if it speaks OpenID Connect or SAML, their admin can connect it."
**Caption:** Any OpenID Connect or SAML provider.

### Scene 8: End card (5 s)
**Screen:** *GroundUp: building blocks for enterprise software* / *Next: auth flows*.
**Narration:** "That's enterprise organizations in GroundUp."
