# Enterprise organizations: a guide for your IT admin

This guide is for the person who sets up an enterprise organization for their company in an app built on GroundUp, and looks after it afterwards. The examples use Project Tracker, GroundUp's sample app, whose addresses look like `https://acme.projecttracker.com`; your app's names and addresses differ, the steps do not.

An enterprise organization is for a company that keeps its own accounts in its own sign-in system, such as Microsoft Entra ID, Okta or Google Workspace. Your people sign in to the app with their work accounts, on your organization's own address, and nobody in the app's company is involved. The organization has its own sign-in realm in Keycloak (the app's sign-in service), so its users, passwords, sessions and signing keys are separate from every other customer's.

## How it fits together

1. Someone creates the organization and invites its **first admin**.
2. The first admin accepts on the organization's address and creates a password account there.
3. The first admin connects your company's sign-in system in the organization's **realm console**, and names it in the app.
4. Your people open the organization's address and sign in with their work accounts. Nobody registers: Keycloak makes their account from your sign-in system's the first time, and the app makes them a member.
5. Your sign-in system decides who can sign in at all (for example, only people in a group you assign the app to). The app decides what they can do once in, with roles.

For your developers: each of these steps is drawn, request by request, in [auth-flows.md](auth-flows.md#enterprise-organizations).

## 1. Create the organization

If the app lets you create one yourself, it is on your **Session** page: **Create an enterprise organization**. Otherwise ask the app's administrators.

- **Organization name**: your company's name.
- **Slug**: suggested from the name. It becomes the organization's address (`acme` gives `https://acme.projecttracker.com`), and it cannot be changed or reused, so choose carefully.
- **First admin's email**: the person who will set up the sign-in. It can be you.

After **Create**, the dialog shows the first admin's invitation link with **Copy link**. Send it to the first admin. It is shown only once (the app keeps only a fingerprint of it) and works only for the invited email. If the link is lost before the first admin joins, open **Your enterprise organizations** on your Session page › **First admin** › **Resend**, which gives a new link (the old one stops working).

You do not become a member of the organization by creating it. Once the first admin has joined, the organization's own admins manage it.

## 2. The first admin joins

1. Open the invitation link. It opens on the organization's address; if it is opened somewhere else, it moves there by itself.
2. **Accept invitation**. Keycloak shows a **Register** page titled with your organization's name. Choose a password and fill in your email (Keycloak fills only the username), first and last name.
3. Confirm your email when Keycloak asks (see [Email](#email) if it says it could not send one).

You are now the organization's **Tenant Admin**. Registration in the organization's realm closes as you join: from now on, accounts come only from your company's sign-in system.

Keep this password account. It is your way in when your company's sign-in is misconfigured or down: once you name your company's sign-in in the app (step 3), the sign-in page also offers **Sign in with a password account**.

## 3. Connect your company's sign-in system

You do this in the organization's realm console, a part of Keycloak your Tenant Admins may use.

**Open it:** in the app, gear › **Sign-in** › **Open the realm's console**. You are signed in with your organization account.

**What you can do there.** Tenant Admins have three rights in the realm, and nothing else:

| You can | You cannot |
|---|---|
| Add, change and remove identity providers (**Identity providers**) | Change the app's own client, its keys, or the realm's login rules |
| Look at **Realm roles**, **Realm settings** and **User federation** | Manage users, clients or authentication flows |

The app checks every day that the realm's users have no other console rights, removes any that were added, and reports to the app's administrators any it may not remove.

### OpenID Connect (Entra ID, Okta, Google Workspace and most others)

1. In your sign-in system, register a web application for the app. It needs:
   - **Redirect URI:** shown at the top of Keycloak's **Add OpenID Connect provider** page (step 3 below), for example `https://auth.projecttracker.com/realms/org-…/broker/corp/endpoint`. It ends with the alias you choose.
   - **Scopes:** `openid`, `email`, `profile`.
   - A **client ID** and a **client secret** for Keycloak to use.
   Entra ID: [Register an application](https://learn.microsoft.com/entra/identity-platform/quickstart-register-app) (platform **Web**; the secret under **Certificates & secrets**). Okta: [Create an OIDC app integration](https://help.okta.com/en-us/content/topics/apps/apps_app_integration_wizard_oidc.htm) (**Web Application**, sign-in redirect URI as above).
2. In the console, **Identity providers**, and choose **OpenID Connect v1.0** (on an empty realm, a card; afterwards **Add provider**).
3. Fill in:
   - **Alias**: a short name, for example `corp`. You will enter it in the app, and it is part of the redirect URI.
   - **Display name**: what people see, for example your company's name.
   - **Use discovery endpoint**: on. **Discovery endpoint**: your sign-in system's address ending in `/.well-known/openid-configuration` (Entra ID: `https://login.microsoftonline.com/{your tenant ID}/v2.0/.well-known/openid-configuration`). A green tick means Keycloak read it.
   - **Client authentication**: **Client secret sent as post** (or what your sign-in system expects). **Client ID** and **Client Secret** from step 1.
   - **Add**.
4. On the provider's page, under **Advanced settings**, turn on **Trust Email**, then **Save**. Your sign-in system has already confirmed your people's emails; without this, Keycloak treats them as unconfirmed, and invitations will not match them when they sign in (an invitation link still works, because it proves the person).

### SAML

Choose **SAML v2.0** instead. Give your sign-in system Keycloak's service provider metadata, at `{the realm's address}/broker/{alias}/endpoint/descriptor` (for example `https://auth.projecttracker.com/realms/org-…/broker/corp/endpoint/descriptor`), and give Keycloak your sign-in system's metadata address (**SAML entity descriptor**). Make sure your sign-in system sends the email address, and turn on **Trust Email** as above.

### Name it in the app

In the app, gear › **Sign-in** › **Company sign-in**: the alias (`corp`), **Save**. From now on **Sign in** on your organization's address goes straight to your company's sign-in. Leave it empty to show the realm's own page, with a button per identity provider.

## 4. Your own two accounts become one

The first time you sign in through your company's sign-in, Keycloak notices that your password account has the same email and asks: **Account already exists** › **Add to existing account**. Keycloak then confirms that the account is yours, by email or, under **Try Another Way** › **Username and password**, with your password account's password. Afterwards both ways sign you in as the same person, with the same roles.

## 5. Who gets in

Gear › **Sign-in** › **Who can join at their first sign-in**:

- **Anyone the company sign-in lets in** (the default): everyone your sign-in system lets through becomes a member at their first sign-in, with the organization's **default role**. Your sign-in system is the gate: assign the app only to the people or groups who should have it.
- **Invited people only**: only people with an invitation for their email join; anyone else is told that the organization lets in invited people only, and nothing is created.

**The default role** is set on gear › **Roles**, in the box at the top (**Set** or **Change**). Without one, people who join get no role until an admin gives them one. Make roles with the permissions your people need first.

**Invitations** (gear › **Invitations** › **Invite**) pre-assign a role. Enter several emails at once, one per line or separated by commas. After sending, each invitation's link is shown once with **Copy link**; send it to the person (the app emails it too when it is set up to send email). An invited person can also just sign in on the organization's address: their confirmed email matches the invitation, under either policy.

**Join links** are not available for enterprise organizations: your sign-in system decides who comes in.

## 6. People outside your company

Add them to your own sign-in system as guests (Entra ID B2B guests, Okta external users), and they sign in like everyone else. The app has no separate accounts for outsiders in an enterprise organization.

## 7. When people leave

- **Remove them in your sign-in system.** They cannot sign in again. Someone already signed in keeps their session until it runs out (the app's session lifetime, set by the app's administrators).
- **Remove them in the app** (gear › **Members**, click the person, **Remove from …**) to end their access at once. If they sign in through your company again, they are told their access was removed; they are never re-added automatically.

Automatic removal when someone leaves your sign-in system (SCIM) is planned.

## Email

The organization's realm sends email for registration and account checks with the app's mail settings. If Keycloak says "We are sorry… Failed to send email, please try again later.", the realm cannot send mail: ask the app's administrators (they set the mail server's password for new realms). In the meantime, an account check offers **Try Another Way**, and the app's administrators can mark a person's email confirmed in Keycloak.

## Quick reference

| Task | Where |
|---|---|
| Connect or change the company sign-in | gear › **Sign-in** › **Open the realm's console** › **Identity providers** |
| Name the company sign-in, choose who can join | gear › **Sign-in** |
| Default role | gear › **Roles**, the box at the top |
| Invite people, copy their links | gear › **Invitations** › **Invite** |
| Remove someone | gear › **Members** › the person › **Remove from …** |
| Sign in when the company sign-in is down | the sign-in page › **Sign in with a password account** |
