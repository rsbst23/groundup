# Sample Web App — Testing Manual

A script for testing GroundUp by hand through the sample web app. Each page story (GU-88 to GU-97) adds its part. The API guide, [MANUAL_TESTING.md](../../.kiro/specs/phase-10c-auth-dispatcher/MANUAL_TESTING.md), stays as the Swagger and API reference; this manual replaces it part by part as the pages arrive.

Each part says who you are, what state you start in and what state you leave behind.

---

## How to Use This Guide

### The test users

The same people as the API guide.

| Name | Email | Password | Role in this script |
|---|---|---|---|
| **Sam** | `admin@example.com` | `Admin123!Admin` | The system administrator (System Admin), created by the setup wizard's first-admin step. |
| **Alice** | `testuser@example.com` | `Test123!` | Founds `My Test Org`; its Tenant Admin. |
| **Bob** | `member@example.com` | `Test123!` | A regular member. |
| **Carol** | `invitee@example.com` | `Test123!` | Has no account until Alice invites her. |

Parts 1 and 2 need a user who already exists (any user from the API guide); Part 3 creates Alice and Bob from scratch; Part 5 creates Carol through an invitation.

### What state you are in after each part

| Part | What it tests | You end as |
|---|---|---|
| 1 | The scaffold: layout, session banner, errors, the Requests panel, CSRF | signed in, as you started |
| 2 | Returning to the app after sign-in (`returnUrl`) | signed in |
| 3 | Sign-in, session and organizations (the API guide's Parts 2 to 10 and 14.1 to 14.3) | Alice, in My Test Org |
| 5 | Members, invitations and join links (the API guide's Parts 15 and 16) | Bob, in My Test Org |
| 7 | Scoped access: child organizations, workspaces, roles given below, System members (GU-105; scripted in e2e/) | Sam, at System |
| 8 | Each tab in its own scope: two workspaces and two organizations side by side, the default scope (GU-112; scripted in e2e/) | Sam, at System |
| 10 | Implicit access: private and open workspaces, who sees what and why (GU-116; partly scripted in e2e/) | Alice, in My Test Org |

### Words used

- **Banner:** the strip under the app bar showing who is signed in, the current tenant, roles and the token's expiry.
- **Requests panel:** the drawer opened with the **Requests** button in the app bar. It lists the app's recent API calls with headers and bodies.

---

## Before You Start

Keycloak and Mailpit need no manual setup: the realm, both clients, the redirect URIs and the email settings come from `apps/ProjectTracker/keycloak/realm.json`. See `apps/ProjectTracker/keycloak/keycloak.md`. The dev names are Project Tracker's: database `project_tracker`, realm `project-tracker`, clients `project-tracker-app` and `project-tracker-admin`.

1. **A fresh environment** (the first time, or to start again from empty), from the repo root with the app stopped:
   ```powershell
   .\scripts\dev-reset.ps1
   ```
   It asks first, then deletes the Postgres and Keycloak volumes (every organization, user and setting, and the Keycloak users), starts fresh containers (Postgres, Keycloak, Mailpit), waits for Postgres and applies both migrations. Add `-Force` to skip the question.
2. **Start the API and the web app.** In Kiro, pick **API + Web app** in the Run and Debug dropdown and press F5. The browser opens http://localhost:5173. If it opens before the API is ready, reload once. After a reset, the console reports Keycloak validation errors until step 3 has run; that is expected.
3. **Setup**, after a reset:
   ```powershell
   .\scripts\dev-setup.ps1
   ```
   It runs the setup wizard (Part 4) and creates the first admin, `admin@example.com` / `Admin123!Admin`. Then restart the app (Shift+F5, F5).
4. **Sign up the test users** (Part 3) after a reset.

**After GU-115, reset once:** the migrations were squashed into one per context and the dev names changed, so an older database or realm does not carry over. Remove the old containers and their data first (they hold ports 5432 and 8080), then run step 1:
```powershell
docker compose -p groundup down -v
```

**Keeping your data instead:** start the containers from `apps/ProjectTracker` with `docker compose -f docker-compose.yml -f docker-compose.keycloak.yml up -d`, and after pulling new migrations (app stopped) apply them:
```powershell
dotnet ef database update --project apps/ProjectTracker/ProjectTracker.Api --startup-project apps/ProjectTracker/ProjectTracker.Api --context ProjectTrackerDbContext
$env:GROUNDUP_DESIGN_CONNECTION = 'Host=localhost;Port=5432;Database=project_tracker;Username=project_tracker;Password=project_tracker_dev'
dotnet ef database update --project src/GroundUp.Auth.Data.Postgres --startup-project apps/ProjectTracker/ProjectTracker.Api --context AuthDbContext
```

---

## Part 1: The Scaffold

**You start:** signed out (or signed in; step 1.2 signs you out of the app).
**You end:** signed in as the user you chose.

### 1.1 Layout and navigation
1. Click each item in the menu. **Expected:** each page except Home names the story that builds it (with a Jira link), and the menu highlights the current page.
2. On a placeholder page, reload the browser. **Expected:** the same page comes back.
3. Open **Data**. **Expected:** the address is `/s/{scope}/data`, the scope this tab works in (Part 8). Add `?page=3` to it. **Expected:** "page = 3". Then `?page=abc`. **Expected:** "page = 1".
4. Open http://localhost:5173/nope. **Expected:** "Page not found" with a link to Home.

### 1.2 Signed out
1. Click **Sign out** in the top bar (if signed in). Keycloak signs you out and returns you to Home.
2. **Expected:** the banner says "Not signed in" and the top bar shows **Sign in**.

### 1.3 Sign in
1. Click **Sign in** in the top bar and sign in at Keycloak. Its address contains `redirect_uri=http%3A%2F%2Flocalhost%3A5173%2Fauth%2Fcallback` (the web app's host).
2. **Expected:** you are back on Home. If you belong to several organizations, the **Choose an organization** dialog is open; pick one.
3. Without the app (Swagger on port 5173, `POST /auth/login` with no `returnUrl`, open `redirectUrl`), the sign-in ends on the callback's JSON instead, as for API clients.
4. **Expected:** the banner shows your email, the current tenant's name (or "No current tenant" if you have several organizations and have not chosen one), your roles, and "Token expires in m:ss" counting down.

### 1.4 The Requests panel
1. Click **Requests**. **Expected:** `GET /auth/me` and `GET /auth/me/tenants` with status 200 and durations. Select one to see its headers and bodies.
2. Rows marked **cancelled** are calls the app cancelled itself (in development React renders pages twice). They are not errors.
3. **Clear** empties the list; **Copy as JSON** copies it.

### 1.5 An error, with its code and correlation ID
1. On Home, click **Call a tenant endpoint (GET /api/members)**.
2. **Expected**, depending on the session:
   - with a current tenant and the TenantAdmin role: "GET /api/members succeeded"
   - with no current tenant: an error panel with **HTTP 403**, the code **TENANT_REQUIRED**, a message and a correlation ID with a copy button
3. For the error case: copy the correlation ID and find the same ID on the call in the Requests panel and in the sample API's log.

### 1.6 A cookie POST without manual CSRF
1. On Home, click **Send a cookie POST (POST /auth/refresh)**. **Expected:** "POST /auth/refresh succeeded (the CSRF token was sent)".
2. In the Requests panel:
   - `GET /auth/csrf` came first; its response body shows `{ "token": "***" }`
   - `POST /auth/refresh` has `"x-csrf-token": "***"` in its request headers
   The real value never appears in the panel.
3. Click the button again. **Expected:** no new `GET /auth/csrf` (the token is reused).

### 1.7 The API is not running
1. Stop the app (Shift+F5 stops both), then start only the web app: in a terminal, `cd apps/ProjectTracker/ProjectTracker.Web` and `npm run dev`. Open http://localhost:5173.
2. **Expected:** "The sample API is not reachable", with an error panel and a **Reload** button.
3. Stop it (Ctrl+C) and start both again with F5.

**Record the result** (date, and anything that did not match) in `.kiro/specs/phase-10t-web-scaffold/tasks.md`, task 4.4.

---

## Part 2: Returning to the App After Sign-In (GU-87)

A sign-in comes back to the page it started from. Behind the scenes the app sends `returnUrl=/session?next=<page>`, the callback redirects to the Session page with the outcome, and the Session page continues to `next`.

**You start:** signed in as a user with **one** organization. **You end:** signed in.

### 2.1 Back on the page you started from
1. Click **Sign out** in the top bar (it signs out everywhere, so Keycloak asks for the password).
2. Open **Data** and add a search value to the address: `/s/{scope}/data?page=3`.
3. Click **Sign in** in the top bar and sign in.
4. **Expected:** you land on `/s/{scope}/data?page=3` ("page = 3"), signed in. In the browser history there is no extra entry for the Session page (Back goes to the page before Data).

### 2.2 A return URL that is not a path on this site
The app never builds one, so check the API directly: in Swagger on port 5173, run `POST /auth/login` with **returnUrl** `https://example.com`.
**Expected:** `400` with `"errorCode": "INVALID_RETURN_URL"`. `//example.com` and `/auth/callback` are refused the same way.

### 2.3 An error comes back to the app too
1. In Swagger on port 5173, run `POST /auth/login` with **returnUrl** `/session` and copy `redirectUrl`.
2. Open it in a **private window** (which does not have the sign-in cookie set in the normal window) and sign in.
3. **Expected:** the private window shows the Session page with "The sign-in did not complete: CSRF_STATE_MISMATCH", an explanation and **Sign in again**. Close the private window.

### 2.4 Crafted values are ignored
1. Open http://localhost:5173/session?result=hacked&error=%3Cb%3Ehi%3C%2Fb%3E&next=https%3A%2F%2Fexample.com.
2. **Expected:** no message, and you are not sent anywhere. Values that do not match the known forms are dropped.

---

## Part 3: Sign-In, Session and Organizations (GU-89)

The API guide's Parts 2 to 10 and 14.1 to 14.3, from the browser. Same people, same order, same states; run them once, in order, from a clean start (the API guide's "Resetting a Test User" for `testuser@example.com` and `member@example.com`, and `default-tenant-slug` empty).

**Where things are:**
- **Session page:** sign-in and sign-up when signed out; session details, **Refresh token**, your organizations (**Switch**, **Leave**), **Create an organization**, and the two sign-out buttons when signed in.
- **Top bar:** **Sign in**, or **Sign out** (everywhere: the app and Keycloak).
- **Banner:** who you are, the current organization, roles, the token countdown, and **Choose organization** when you have none selected.
- **Organization picker:** a dialog that opens on its own after a sign-in that needs a choice.

| Part | What it tests | You end as |
|---|---|---|
| 3.1 | Alice signs up and creates My Test Org | Alice, in My Test Org |
| 3.2 | Alice logs in (one membership) | Alice, in My Test Org |
| 3.3 | Second organization, the picker | Alice, in My Test Org, two organizations |
| 3.4 | The last TenantAdmin cannot leave | unchanged |
| 3.5 | Simple sign-up through the default tenant (Bob) | Bob, in My Test Org |
| 3.6 | A member leaves | Bob, no current tenant |
| 3.7 | Rejoining through the default tenant | Bob, in My Test Org |
| 3.8 | Nowhere to go | Bob, no current tenant |
| 3.9 | Creating an organization from a tenantless session | Bob, in Tenantless Org |
| 3.10 | Forced sign-in and the session times | Alice, in My Test Org |

### 3.1 Alice signs up and creates an organization
1. Signed out, open **Session**. Type `My Test Org` in **Organization name** and click **Sign up and create it**.
2. Keycloak opens its **registration** form. Register `testuser@example.com` / `Test123!`, first name `Test`, last name `User`.
3. **Expected:** the Session page says "Signed in". Session details: email `testuser@example.com`, current tenant **My Test Org**, role **TenantAdmin**. **Your organizations** lists My Test Org as current.

### 3.2 Alice logs in (one membership)
1. Top bar **Sign out**, then open **Members** and click **Sign in**. Sign in as Alice.
2. **Expected:** you land back on **Members**, in My Test Org (banner), with no picker.

### 3.3 Second organization and the picker
1. On **Session**, **Create an organization**: `Second Org`. **Expected:** "Created Second Org (second-org)" with **Switch to it**; the banner still shows **My Test Org** (creating does not move you). Your organizations: two, My Test Org current.
2. Refusals: an empty name cannot be submitted; a name over 200 characters shows "At most 200 characters".
3. Top bar **Sign out**. Open **Members**, click **Sign in**, sign in as Alice.
4. **Expected:** you land on **Members** with the **Choose an organization** dialog open, listing both. The banner says "No current tenant" with no roles.
5. Click **Not now**. **Expected:** the dialog closes; the banner shows **Choose organization**. (Pages with organization data would show `TENANT_REQUIRED` now; Home's **Call a tenant endpoint** shows it.)
6. Click **Choose organization**, pick **My Test Org**. **Expected:** the dialog closes; the banner shows My Test Org and TenantAdmin. Home's **Call a tenant endpoint** succeeds.
7. On **Session**, **Switch** to Second Org and back. Each time the banner and "current" follow; the sign-in time in Session details does not change.

### 3.4 The last TenantAdmin cannot leave
1. On **Session**, **Leave** on **Second Org**, and confirm.
2. **Expected:** an error panel: **HTTP 403**, **LAST_ADMIN**, "You are the only TenantAdmin of this organization…". Both organizations are still listed.

### 3.5 Simple sign-up through the default tenant (Bob)
1. Set the default tenant to `my-test-org` (the API guide's Recipe 3) and restart the app (Shift+F5, F5).
2. Top bar **Sign out** (Alice's Keycloak session must end, or Keycloak refuses to register someone else).
3. On **Session**, click **Sign up without an organization**. Register `member@example.com` / `Test123!`, first name `Bob`, last name `Member`.
4. **Expected:** "Signed in"; current tenant **My Test Org**; **no roles**; one organization, standard, current.

### 3.6 A member leaves (Bob)
1. On **Session**, **Leave** on **My Test Org**, and confirm.
2. **Expected:** the banner says "No current tenant"; Session details show no current tenant and no roles; **Your organizations** is empty. No picker opens (it only opens after a sign-in). Home's **Call a tenant endpoint** gives **403 TENANT_REQUIRED**.
3. The API guide's 7.3 (database) and 7.4 (a saved token stops working) still need Swagger, curl and SQL; run them there if you want that check.

### 3.7 Rejoining through the default tenant (Bob)
1. Top bar **Sign out**, then **Sign in** as Bob.
2. **Expected:** current tenant **My Test Org**, no roles. (The API guide's Part 8 step 5 checks in the database that the same membership row was reused.)

### 3.8 Nowhere to go (Bob)
1. On **Session**, **Leave** My Test Org.
2. Clear the default tenant (Recipe 3 with `''`) and restart the app.
3. Top bar **Sign out**, then **Sign in** as Bob.
4. **Expected:** the Session page says "Signed in. You do not belong to any organization yet; create one below." (with no organizations you stay on the Session page, whatever page you started from). No current tenant, no roles, no organizations.

### 3.9 Creating an organization from a tenantless session (Bob)
1. **Create an organization**: `Tenantless Org`. **Expected:** "Created Tenantless Org"; the banner still says "No current tenant" and now shows **Choose organization**.
2. Click **Switch to it**. **Expected:** current tenant **Tenantless Org**, role **TenantAdmin**; Home's **Call a tenant endpoint** succeeds.

### 3.10 Forced sign-in and the session times (Alice)
1. Top bar **Sign out**, **Sign in** as Alice with the password, and choose **My Test Org** if asked. On **Session**, note **Signed in with password** and **Token expires**.
2. Wait 2 minutes. On **Session**, click **Sign out of this app** (Keycloak keeps its session), then **Sign in**. **Expected:** no Keycloak form (single sign-on), and **Signed in with password** is the **same** time as in step 1; **Token issued** is later.
3. **Refresh token**. **Expected:** **Token issued** and **Token expires** move forward; **Signed in with password** does not.
4. **Sign out of this app**, then **Sign in and ask for my password**. **Expected:** Keycloak shows the form; afterwards **Signed in with password** is now.
5. (The API guide's 14.4, an old session asking for the password because of `max_age`, needs the session settings changed as SuperAdmin; it moves here with the settings pages, GU-91.)

**Record the result** in `.kiro/specs/phase-10t-web-session/tasks.md`, task 3.2.

---

## Part 4: Setup Wizard (GU-88)

The browser pages are not written yet (GU-88). Until then, `.\scripts\dev-setup.ps1` runs the wizard through the API (Before You Start, step 3); the API guide's Part 1 shows the same calls by hand. Parts are numbered by story, so Part 5 comes before Part 4 exists.

---

## Part 5: Members, Invitations and Join Links (GU-90)

The API guide's Parts 15 and 16, from the browser. Start after Part 3: Alice is TenantAdmin of My Test Org, and Bob is no longer a member of it.

**Where things are:**
- **Members:** the organization's members, their roles (a chip per role, with why it is held when that is more than a manual grant), **Add role**, the chip's delete button, **Remove**.
- **Invitations:** **Invite**, and **Resend** and **Revoke** for pending and expired invitations.
- **Join links:** **Create link**, and **Regenerate** and **Revoke** for active links. A link is shown once, with **Copy**.
- **Mailbox** (Development only): the invitation emails the API kept instead of sending them, with their links. It needs a signed-in user, so copy a link before signing out.
- **Accept and join pages** (`/invite/…`, `/join/…`): what a link is for, **Accept** or **Join**, **Sign in as someone else**, and the outcome after the sign-in.

Buttons you do not have the permission for are disabled; hover to see which permission. The API checks every request anyway, and its refusals appear in an error panel above the table.

| Part | What it tests | You end as |
|---|---|---|
| 5.1 | Set up (once): the accept URL, a Member role | Alice, in My Test Org |
| 5.2 | The members list and the last-admin guard | unchanged |
| 5.3 | Alice invites Carol | Alice |
| 5.4 | Carol accepts and registers | Carol, in My Test Org |
| 5.5 | An invitation works once | Carol |
| 5.6 | Resend and revoke | Alice |
| 5.7 | The wrong account accepts an invitation | Alice |
| 5.8 | A join link for Bob, and its maximum uses | Bob, in My Test Org |
| 5.9 | Regenerate, revoke, and an existing member | Alice |
| 5.10 | What a member without admin permissions sees | Bob |

### 5.1 Set up (once)
1. **Restart the app** (Shift+F5, F5) so the sample API seeds the accept URL: in Development it sets `auth.invitations.accept-url` to `http://localhost:5173/invite/{token}` when it is empty. If the web app runs on another port, change the setting through Swagger (the API guide's 15.1, step 3).
2. **A Member role**: Part 6.1, step 2 (Roles › New role). Skip it if it exists already.
3. **Optional: let Members see the member list** (for 5.10): Part 6.2 (the Member basics policy with `auth.members.read`, attached to Member).

### 5.2 The members list and the last-admin guard (Alice)
1. Open **Members**. **Expected:** Alice, Active, with the chip **TenantAdmin · Provisioning** (she got it by creating the organization).
2. Click the delete button on Alice's **TenantAdmin** chip. **Expected:** an error panel: **HTTP 409**, **LAST_ADMIN**. The chip stays.
3. Click **Remove** on Alice and confirm. **Expected:** the same **LAST_ADMIN** refusal.

### 5.3 Alice invites Carol
1. Open **Invitations** and click **Invite**. Email `invitee@example.com`, role **Member**, no expiry. **Send invitation**.
2. **Expected:** "Invitation sent to invitee@example.com. In Development no email goes out: open the Mailbox page…". The list shows the invitation, **Pending**, expiring in 7 days.
3. Open **Members**. **Expected:** Carol (`invitee@example.com`), **Pending**, chip **Member · Invitation**.
4. Open **Mailbox**. **Expected:** the email to `invitee@example.com` for My Test Org, role Member. Right-click **Open the invitation** and copy the link.
5. Refusals: **Invite** `invitee@example.com` again. **Expected:** in the dialog, **409 INVITATION_PENDING**. An address that is not an email cannot be submitted.

### 5.4 Carol accepts and registers
1. Top bar **Sign out** (Alice's Keycloak session must end, or Keycloak refuses to register someone else).
2. Paste the link into the address bar. **Expected:** the **Invitation** page: "Join **My Test Org** as **Member**", with **Accept invitation** and **Sign in as someone else**. No sign-in was needed to see it.
3. Click **Accept invitation**. **Expected:** Keycloak's **registration** form with `invitee@example.com` filled in (Carol has no account). Register with `Test123!`, first name `Carol`, last name `Invitee`.
4. **Expected:** back on the Invitation page: "You joined My Test Org", with **Session** and **Members** buttons. The banner shows Carol in My Test Org with the Member role. The address no longer has `?result=…`.

### 5.5 An invitation works once
1. Reload the same link. **Expected:** "This invitation was already used." and no buttons.

### 5.6 Resend and revoke (Alice)
1. Top bar **Sign out**, **Sign in** as Alice (choose My Test Org if asked).
2. **Invitations** → **Invite** `nobody@example.com`, Member. In **Mailbox**, copy its link (link A).
3. Back on **Invitations**, **Resend** it. **Expected:** "A new invitation was sent… The old link no longer works." **Mailbox** now has a second email (link B).
4. Open link A. **Expected:** "This link is not valid." Open link B. **Expected:** "Join My Test Org as Member".
5. **Revoke** the invitation and confirm. **Expected:** status **Revoked**; **Members** no longer lists `nobody@example.com`; link B now says "This was withdrawn by the organization."

### 5.7 The wrong account accepts an invitation (Alice)
1. **Invite** `someone@example.com`, Member, and copy its link from **Mailbox**.
2. Still signed in as Alice, open the link and click **Accept invitation**. Keycloak asks for credentials (you are signed in with a different email); sign in as **Alice**.
3. **Expected:** the Invitation page shows **INVITATION_EMAIL_MISMATCH** ("The invitation was sent to a different email address…") with **Sign in as someone else**. Alice's session is unchanged.
4. Revoke the invitation afterwards (**Invitations** → **Revoke**).

### 5.8 A join link for Bob, and its maximum uses
1. As Alice, **Join links** → **Create link**: role **Member**, maximum uses `1`. **Expected:** the link dialog: `http://localhost:5173/join/…`, "This link is shown only now". **Copy** it, then **Done**. The list shows it **Active**, uses `0 / 1`.
2. Top bar **Sign out**. Open the link. **Expected:** the **Join link** page: "Join **My Test Org** as **Member**".
3. **Join**, sign in as **Bob**. **Expected:** "You joined My Test Org"; the banner shows Bob in My Test Org with Member.
4. Open the same link again. **Expected:** "This link has reached its maximum number of uses."

### 5.9 Regenerate, revoke, and an existing member (Alice)
1. Top bar **Sign out**, **Sign in** as Alice. **Join links**: the first link shows **Used up**, `1 / 1`, with no actions.
2. **Create link**: Member, no maximum. Copy it (link C).
3. Open link C (still Alice) and **Join**. **Expected:** "You are already a member of My Test Org. Nothing changed." **Join links** still shows `0 / unlimited` (a member's visit is not counted).
4. **Regenerate** link C and confirm. **Expected:** a new link is shown once. Open link C: "This link is not valid."
5. **Revoke** the new link and confirm. **Expected:** status **Revoked**; opening it says "This was withdrawn by the organization."
6. **Members** lists Alice, Carol and Bob; Carol's chip is **Member · Invitation**, Bob's **Member · Join link**.

### 5.10 What a member without admin permissions sees (Bob)
1. Top bar **Sign out**, **Sign in** as Bob.
2. Open **Members**. **Expected:** with the optional policy from 5.1, the list loads; **Add role**, **Remove** and the chips' delete buttons are disabled, and hovering names the permission (for example "Needs the permission auth.members.manage"). Without it: "Permission needed. You need the permission auth.members.read to see this page." The Requests panel shows no call to `/api/members` (GU-98).
3. Open **Invitations** and **Join links**. **Expected:** the same message with `auth.invitations.send` and `auth.joinlinks.manage`, and no call to their endpoints.

### 5.11 Sorting, searching and filtering (Alice, GU-98)
After 5.9 there are three members, two invitations and three join links.
1. **Members**: click **Email**. **Expected:** sorted by email, the header shows an arrow, and the address bar has `?sort=email`. Click it again: `email desc`, reversed. Click **Name**: sorted by name.
2. Type `car` in **Search name or email**. **Expected:** about a third of a second after you stop typing, only Carol is listed and the address bar has `q=car`. Clear it: everyone is back.
3. **Status**: **Pending**. **Expected:** "Nothing matches." (everyone has joined). **All**: everyone is back.
4. Press the browser **Back** button. **Expected:** the previous view (sort, search, status) comes back. Refresh the page: the same view.
5. **Invitations**: **Status** **Revoked**. **Expected:** only the revoked invitation. Sort by **Role**, **Expires**, **Created**.
6. **Join links**: **Status** **Used up**. **Expected:** only the first link. **Status** **Revoked**: the revoked link. Type `mem` in **Search role**: links for the Member role.
7. Add `?page=9` to the Members address (`/s/{scope}/members?page=9`). **Expected:** the first page (the list moves back to the last page with rows).
8. Use `?sort=bogus&status=x` instead. **Expected:** the normal list: values the page does not understand are dropped, and fields the API does not allow are ignored.

**Record the result** in `.kiro/specs/phase-10t-web-members/tasks.md`, task 5.2 (5.1 to 5.10) and in `.kiro/specs/phase-10t-admin-lists/tasks.md` (5.10 and 5.11).

---

## Part 6: Roles and Policies (GU-97)

The roles and policies pages replace the API guide's 15.1 steps 1 and 2. Start as Alice, TenantAdmin of My Test Org. 6.4 and 6.6 also need Carol, a member (Part 5.4).

### 6.1 Roles and the default role (Alice)
1. Open **Roles**. **Expected:** TenantAdmin with **built-in**, type **Built-in**, policies **All**, **Active** 1 (Alice) and **Pending** 0, no **Delete**. The box above the table says "No default role. New members who join by signing in get no role." (unless one was set earlier).
2. **New role**: name `Member`, description `Regular member`, type Application. **Expected:** the Member role's page opens with no policies, "None." under Effective permissions and "Nobody holds this role." under Members. If Member exists already, the dialog shows **409 ROLE_NAME_TAKEN** (try `member` too: names ignore case).
3. **‹ Roles**, then **Set** (or **Change**) in the default role box and pick Member. **Expected:** "Default role: Member…", and Member has the **default** chip.
4. Open **TenantAdmin**. **Expected:** "TenantAdmin has all permissions in this organization", no policy section, the button reads **Edit description** and the name cannot be changed; **Members** lists Alice.

### 6.2 A policy for Members (Alice)
1. Open **Policies**, **New policy**: name `Member basics`, **Create and choose permissions**. **Expected:** the policy's page opens: "0 permissions", **Available** on the left, **In this policy (0)** on the right.
2. **Available**: type `members` in the search. **Expected:** after a moment only the members permissions; pick **Module** `auth` too. Click **Add ›** on **Read Members** (`auth.members.read`). **Expected:** it shows "In policy" on the left, and on the right with a **new** chip and **Allow** selected; the bar says "1 allowed · 0 denied · unsaved changes: +1, −0".
3. Click **‹ Policies**. **Expected:** the browser asks to discard the unsaved changes; **Cancel** keeps you on the page.
4. **Save**. **Expected:** the **new** chip goes, the bar says "1 allowed · 0 denied", and the Policies list shows Allowed 1, Denied 0.
5. **Remove** it on the right, then **Undo**; then **Remove** and **Discard**. **Expected:** struck through with **Undo** after Remove; back to the saved state after Undo and after Discard.
6. Open **Roles** › **Member** › **Attach policy**, pick Member basics (the dialog shows what it grants), **Attach**. **Expected:** the policy is listed with "1 allowed · 0 denied", and Effective permissions shows the members read permission as **Allowed**, granted by Member basics. **Roles** shows Policies 1 for Member; **Policies** shows Roles 1, and the policy's page lists "Used by: Member".

### 6.3 The catalogue at scale (Alice)
1. On **Member basics**, sort **Available** by **Key** (twice) and **Module**, page through it, and search a key (`settings.read`) and a word of a description. **Expected:** the order and the rows change, the address bar has `available=…`, and the browser **Back** button returns to the previous view without the discard prompt.
2. Pick **Module** `settings` and **Add all N shown**, then **Discard**. **Expected:** every settings permission shown is marked **new**, then gone again.

### 6.4 Members of a role (Alice and Carol)
1. **Roles** › **Member**. **Expected:** Carol is listed if she joined through an invitation with Member (Part 5); otherwise "Nobody holds this role."
2. **Add member**, type `car`. **Expected:** after a moment Carol is offered (a member who already holds the role shows "has the role" and cannot be picked); **Add**. **Expected:** Carol is listed, and the roles list shows Active 1 for Member.
3. **Remove from role** on Carol and confirm. **Expected:** she leaves the table at once and Active goes back to 0. **Members** still lists her (she stays a member). Add her back for 6.6.
4. Status filter **Pending**: open invitations to Member show here (and in the roles list's **Pending** column).

### 6.5 Refusals (Alice)
1. **Roles**: **Delete** on Member. **Expected:** **409 ROLE_IN_USE** with the reasons (it is the default role; members hold it). Clear the default role first to see that reason go.
2. **Policies**: **Delete** on Member basics. **Expected:** **409 POLICY_IN_USE** naming Member.
3. **New role** named `TenantAdmin`. **Expected:** **409 ROLE_NAME_TAKEN**.
4. A throwaway role: **New role** `Temp`, then **Delete** it from its page. **Expected:** the roles list opens and Temp is gone at once.
5. **Roles** › **TenantAdmin** › **Remove from role** on Alice. **Expected:** **409 LAST_ADMIN** (the last TenantAdmin cannot lose the role).

### 6.6 A permission change applies without signing in again (Alice and Carol)
Use two browsers: Alice in your normal one, Carol in a private window (sign in as Carol there). Carol holds Member (6.4).
1. As Carol, open **Members**. **Expected:** the list (Member basics grants `auth.members.read`).
2. As Alice, **Policies** › **Member basics**: **Remove** the members read permission, **Save**.
3. As Carol, reload **Members** (no sign-in). **Expected:** "Permission needed. You need the permission auth.members.read to see this page." (the session reloaded her permissions), and the Requests panel shows no call to `/api/members`.
4. As Alice, add it again and **Save**. As Carol, reload **Members**. **Expected:** the list again.
5. As Carol, open **Roles**. **Expected:** "You need the permission auth.roles.read…" (Member basics does not grant it).

### 6.7 Sorting and search on the lists
1. **Roles**: click **Policies**, **Active** and **Pending** twice (most first), **Type**, **Name**. **Expected:** the order changes and the address bar has `sort=…`. Search `regular`: only Member (its description).
2. **Policies**: sort by **Allowed**, **Denied** and **Roles**; search `basics`.
3. On a role's page, **‹ Roles** returns to the same sort and search; on a policy's page, **‹ Policies** does the same.

### 6.8 Denying a permission, and seeing why (Alice and Carol, GU-103)
Two browsers as in 6.6; Carol holds Member, and Member basics allows `auth.members.read`.
1. As Alice, **Policies** › **New policy** `No member list`. On its page add **Read Members**, then click **Deny** on its row. **Expected:** the row shows a red **Deny** chip; the bar says "0 allowed · 1 denied · unsaved changes: +1, −0". **Save**. **Expected:** the Policies list shows Allowed 0, Denied 1.
2. **Roles** › **Member** › **Attach policy**: pick No member list. **Expected:** the dialog shows "Denies: auth.members.read" in red. **Attach**. **Expected:** the policy row says "0 allowed · 1 denied"; Effective permissions shows the members read permission as **Denied**, granted by Member basics and denied by No member list.
3. As Carol, reload **Members**. **Expected:** "Permission needed. You need the permission auth.members.read…": the Deny wins over Member basics' Allow.
4. As Alice, **Members** › **Permissions** on Carol's row. **Expected:** her name, email and an **Active** chip; a table of every permission. Filter **Effect** **Denied**: one row, **Read Members**, red **Denied**, "Denied by policy No member list (role Member, My Test Org)". Clear the filter: **Allowed** rows say "Allowed by policy Member basics (…)", and the rest **Not granted** with "No policy allows it". Sort by **Effect**, search `members`, pick a **Module**: the address bar keeps `permissions=…`, and **‹ Members** returns to the members list's view.
5. Open **Permissions** on Alice's own row. **Expected:** everything **Allowed**, "TenantAdmin of My Test Org".
6. **Effect changes.** On No member list, switch the row back to **Allow**. **Expected:** a **changed** chip and "1 effect change"; **Discard** removes it.
7. **Clean up:** **Roles** › **Member**: **Detach** No member list. As Carol, reload **Members**: the list again. Delete the policy from **Policies**.
8. A pending member (an open invitation, Part 5.6): their **Permissions** page shows "Roles have no effect until the invitation is accepted." and everything **Not granted**.

**Record the result** in `.kiro/specs/phase-10t-policy-deny/tasks.md`, task 7 (6.1 to 6.7 were recorded under GU-97d).

---

## Part 7: Scoped Access (GU-105)

Organizations, child organizations and workspaces, roles defined at one scope and given at another, and the System members. **Scripted:** `e2e/scoped-access.spec.ts` runs every step below in a browser (`npm run e2e`, see [e2e/README.md](e2e/README.md)); do them by hand to look at the pages. The script uses new people each run; by hand, use Alice and Bob from Part 3 and Part 5 (Bob a member of Alice's organization) and Sam.

Words: a **scope** is System, an organization (a tenant), a child organization, or a workspace. The **path** in the top bar shows where you are (`My Test Org › Case A`); **CHANGE** opens the **scope picker**.

### 7.1 Where you are (Alice)
1. Sign in as Alice. **Expected:** the top bar shows `My Test Org` and **CHANGE**.
2. **CHANGE**. **Expected:** a tree: **System** in grey (it leads to her organization; she cannot enter it), `My Test Org` marked **CURRENT**, and **New workspace** at the bottom. **Close**.

### 7.2 Roles: Defined in and For (Alice)
1. **Roles**. **Expected:** "Roles at My Test Org"; no Type column; **Tenant Admin** with **Built-in**, Defined in **System**, For **People here**. The ⓘ next to **Defined in** and **For** explains each.
2. **New role** `Member`, "Who is this role for?" **People in My Test Org**, **Create**. **Expected:** its page says "Defined in here · For: people here". (Skip if Member exists.)
3. **New role** `Case Reviewer`, **People in each workspace under My Test Org**. **Expected:** "For: each workspace"; in **Roles**, For **Each workspace**.

### 7.3 Bob joins (Alice and Bob)
Part 5 covers invitations; Bob needs to be a member of My Test Org with any role (the script invites him with Member).

### 7.4 A workspace (Alice)
1. **CHANGE** › **New workspace**, name `Case A`, **Create**. **Expected:** the dialog closes and the path reads `My Test Org › Case A`.
2. **Members**. **Expected:** "Members of Case A", the notice "Workspace does not inherit roles: roles held in My Test Org do not count here…", and Alice with **Workspace Admin · Provisioning** (the creator becomes its Admin).

### 7.5 Roles at the workspace (Alice)
**Roles**. **Expected:** Case Reviewer, Defined in **My Test Org**, its **Delete** disabled (hover: "Defined in My Test Org. Change it there."); Member is not listed (it is given in the organization, not in workspaces); the built-in Workspace Admin.

### 7.6 Add members in bulk (Alice)
**Members** › **Add members**. **Expected:** the people of the scopes above who are not here yet, Bob among them with "My Test Org" beside him. Tick Bob, "Give them a role" **Case Reviewer**, **Add 1 person**. **Expected:** the dialog closes; Bob's row shows Case Reviewer. (When some people cannot be added, the dialog stays open and lists them with the reason.)

### 7.7 The details panel (Alice)
Click Bob's row. **Expected:** a panel on the right: status, **Roles here** with Case Reviewer, **+ Add role**, **View effective permissions**, **Remove from Case A**. Remove the Case Reviewer chip (**Expected:** "No roles in Case A."), then **+ Add role** › Case Reviewer (**Expected:** the chip again). **✕** closes the panel.

### 7.8 Bob in the workspace (Bob)
1. Reload, **CHANGE**. **Expected:** `My Test Org` open with `Case A` under it.
2. Click `Case A`, then **Members**. **Expected:** "Permission needed" and why: "Workspace does not inherit roles: roles you hold in My Test Org do not count in Case A…" (Case Reviewer grants nothing yet).

### 7.9 A child organization (Alice)
1. Add one (no page creates them yet), from the repo root:
   ```powershell
   .\scripts\dev-add-child-org.ps1 -Parent 'My Test Org' -Name 'My Test Org West'
   ```
2. **CHANGE**. **Expected:** under `My Test Org`, both `Case A` and `My Test Org West`. Click `My Test Org West`. **Expected:** the path `My Test Org › My Test Org West`.
3. **Roles**: Member, Defined in **My Test Org** (a child organization inherits roles, so Alice, Tenant Admin above, may manage it). **Members**: the page opens (nobody is a member yet).

### 7.10 Search (Alice)
**CHANGE**, type `Case`. **Expected:** `Case A` with `My Test Org` above it; clicking it enters it. Fewer than 2 characters asks for more.

### 7.11 System members (Sam)
1. Sign in as Sam. **Expected:** the path `System`, a **System Admin** chip in the banner, and **System members** in the navigation (System Admins only).
2. **System members**. **Expected:** Sam with **System Admin**. **Remove** on Sam and confirm. **Expected:** **409 LAST_SUPERADMIN** (the last System Admin stays).
3. Add `member@example.com` (Bob) by email. **Expected:** Bob listed with no System roles; **+ Role** offers the System roles (from the System scope). **Remove** Bob. **Expected:** gone; his organization memberships stay.

## Part 8: Each Tab in Its Own Scope (GU-112)

Every page that works in a scope has the scope in its address: `/s/{levelKey}:{scopeId}/...`, for example `/s/workspace:0193…/members`. Each browser tab works in the scope of its address, with one sign-in, so two tabs can show two workspaces, or two organizations, side by side. The scope picker and the top bar's path only move the tab you use them in. **Scripted:** `e2e/scope-per-tab.spec.ts` runs every step below in a browser. By hand, start from the end of Part 7: Alice, Tenant Admin of My Test Org with `Case A`; Bob, a member of My Test Org and of Case A; Sam.

**You end:** Sam, at System.

### 8.1 A second workspace (Alice)
1. As Alice, **CHANGE** › **New workspace** `Case B`, **Create**. **Expected:** the path `My Test Org › Case B` and the address `/s/workspace:…` (the tab went there; nothing else changed).
2. **Members**. **Expected:** "Members of Case B" with Alice only.

### 8.2 Two tabs, two workspaces (Alice)
1. **CHANGE**, Ctrl-click `Case A` (or middle-click). **Expected:** a new tab opens on Case A's **Members** (the picker keeps the page); this tab stays on Case B.
2. In the Case A tab: Bob is listed. In the Case B tab: he is not. Reload both. **Expected:** each tab still shows its own workspace.
3. In the Case B tab, **Add members** › Bob, **Add 1 person**. **Expected:** Bob in Case B. The Case A tab is unchanged; reload it: still Case A.
4. Open the **Requests** panel in either tab. **Expected:** the calls carry `X-GroundUp-Scope` with that tab's scope (not `/auth/me/tenants` and the other `/auth/*` calls, which work on the sign-in itself).

### 8.3 Make this my default (Alice)
1. In the Case B tab, **Session**. **Expected:** "This tab's scope" `My Test Org › Case B`, "Default scope" `My Test Org`, and **Make this my default**.
2. Click it. **Expected:** the default reads `My Test Org › Case B` and the button goes away.
3. Open http://localhost:5173/ in a new tab. **Expected:** it opens Case B. The Case A tab stays in Case A.

### 8.4 A link to a scope you cannot open (Bob)
1. Copy the address of Alice's Case B tab and remove Bob from Case B first (**Members** › Bob › **Remove from Case B**).
2. As Bob, open the address. **Expected:** "You can't open this" (whether it does not exist or he is not a member, the API answers the same, 404 `SCOPE_NOT_FOUND`) and **Go to your default scope**, which takes him to My Test Org.
3. Change the address to `/s/nonsense/members`. **Expected:** the default scope (the address does not name a scope).

### 8.5 Two organizations in two tabs (Sam)
1. As Bob, on **Session**, create an organization `Bob's Org`.
2. As Sam: **CHANGE**, search `My Test`, click `My Test Org`, **Members**. In a second tab: **CHANGE**, search `Bob's`, click `Bob's Org`, **Members**. **Expected:** "Members of My Test Org" (Alice, Bob) and "Members of Bob's Org" (Bob), each in its tab; reloading keeps each.
3. An enterprise organization (its own sign-in) cannot be opened from another organization's session: its tab says to sign in again (`401 REAUTH_REQUIRED`).

---
## Part 9: Settings (GU-91)

**Settings** lists every setting with the value that applies in the tab's scope and where it comes from. A setting's page shows its value at the scopes above (read-only, each with a link to open it), at the tab's scope (changeable here), and at the scopes below, one list per level. A value set at a scope applies to every scope below that has none; **Clear** removes it, so the scope inherits again. The `demo.*` settings (group Demo) exist to try every kind of editor. **Scripted:** `e2e/settings.spec.ts` runs every step below in a browser. By hand, start from the end of Part 8: Alice, Tenant Admin of My Test Org with `Case A` and `Case B`; Bob, a member; Sam. The API guide's Part 11 changes System settings through Swagger; 9.5 does the same here.

**You end:** Sam, at System; `demo.text` has no System value, and the setting and group of 9.6 are deleted.

### 9.1 A value at the organization (Alice)
1. As Alice, in My Test Org, **Settings**. **Expected:** "Settings at My Test Org", each setting with **Value here** and **From** (Default for the `demo.*` settings).
2. Search `demo.count`, click **Count**. **Expected:** "Count", "demo.count · Whole number, 0 to 100 · Default 1"; under **Here: My Test Org** an empty Count field with "Inherits 1 from the default"; under **Below My Test Org**, the lists **Child tenants** and **Workspaces** with their counts, Case A and Case B inheriting 1.
3. Enter `25`, **Save**. **Expected:** **Clear** appears next to Save; Case A and Case B read "Inherits 25 from My Test Org".
4. Enter `500`, **Save**. **Expected:** "Could not save Count", HTTP 400 `VALIDATION_FAILED` with the server's message; the value stays 25.

### 9.2 An override in a workspace (Alice)
1. On the same page, Case A's row, **Set**: enter `40`, **Save**. **Expected:** Case A reads "40 set here" with **Change** and **Clear**; Case B still inherits 25.
2. Turn on **Only show overrides**. **Expected:** only Case A in Workspaces; the address has `?overrides=true`, and a reload keeps it.

### 9.3 Two tabs, two scopes (Alice)
1. In a second tab, open Case A (**CHANGE**, Ctrl-click Case A), **Settings** › **Count**. **Expected:** **Here: Case A** shows 40; **Above Case A** shows My Test Org with 25 and **Open My Test Org**, and System inheriting from the default. Nothing above can be changed from here.
2. Reload the first tab. **Expected:** it still shows My Test Org with 25.
3. In the Case A tab, **Clear**. **Expected:** "Inherits 25 from My Test Org". Enter `40` and **Save** again for the next step.

### 9.4 Reading below without changing (Alice and Bob)
1. As Alice, **Policies** › **New policy** `Settings reader` with `settings.read` and `settings.read-below`, **Save**. **Roles** › **New role** `Settings viewer` for the people in My Test Org, **Attach policy** › Settings reader. Invite Bob with Settings viewer (or give him the role on **Members**).
2. As Bob, **Settings** › **Count**. **Expected:** My Test Org reads "25 set here" and "you cannot change it here", with no field; Case A reads "40 set here", Case B "Inherits 25 from My Test Org", none with **Set** or **Change**.
3. Without `settings.read-below`, the rows below show only "Set (you cannot read it)" or "Not set": a value is not shown to someone who may not read it.

### 9.5 A value at System (Sam)
1. As Sam, at System, **Settings** › **Text** (`demo.text`). Enter `Hello from System`, **Save**. **Expected:** **Clear** appears; every tenant below inherits it.
2. As Alice, in My Test Org, **Settings** › **Text**. **Expected:** "Inherits Hello from System from System".
3. As Sam, enter `Hello 2`, **Save**. **Expected:** 400 "Letters and spaces only." (the setting's pattern, checked by the server). **Clear**. **Expected:** "Inherits hello from the default".
4. **Secret** (`demo.api-key`): the stored value is never sent to the browser; the field is "New API key" and starts empty. **Locked** (`demo.locked`) is read-only: no field anywhere.

### 9.6 Settings admin (Sam and Alice)
1. As Sam, **Settings admin** (in the navigation for System Admins only). **Expected:** tabs **Definitions** (every setting, hidden ones too, with type, group, levels and flags), **Groups** and **Levels** (System, Tenant, Workspace; read-only, the application registers them in code).
2. **Groups** › **New group**: key `colors`, name `Colors`, **Create**. **Expected:** the group in the list.
3. **Definitions** › **New setting**: key `demo.favorite`, name `Favorite`, group Colors; **Add option** twice: `red`, `blue`; keep the three levels; **Create**. **Expected:** the setting in the list with group Colors and "System, Tenant, Workspace". **Create** stays disabled while the key or the name is missing or a field is invalid (an option value twice, a minimum length above the maximum, a bad pattern).
4. **New setting** with the key `demo.favorite` again. **Expected:** "Could not save the setting", HTTP 400 "A setting definition with key 'demo.favorite' already exists"; **Cancel**.
5. As Alice, **Settings**: search `favorite`. **Expected:** Favorite in group Colors, with no value. Open http://localhost:5173/ › **Settings admin** is not in her navigation; adding `/admin` to the Settings address shows "System Admin required".
6. As Sam, **Delete** Favorite (the dialog says its values at every scope go too), then **Groups** › **Delete** Colors (its settings would stay, in no group). **Expected:** both gone.

---
## Part 10: Implicit Access (GU-116)

**Scripted:** `e2e/implicit-access.spec.ts` runs a short version (a private, a read-only and an editable workspace for an organization member). Do this part by hand to see each rule at work. Start from the end of Part 9: Alice, Tenant Admin of My Test Org; Bob and Carol, members of My Test Org (Part 5). If Bob was removed from Case B in 8.4, that does not matter here.

**You end:** Alice, in My Test Org; Bob is no longer a member of My Test Org.

### 10.0 What this part is about

Until now, there was one way into a workspace: be added to it. Every member of a workspace is listed on its **Members** page and has the roles given to them there. This is an **explicit** membership.

Jira has a second way, and Project Tracker will need it for projects (GU-113). A Jira project has an **access level**:

| Jira access level | Who can open the project | Here |
|---|---|---|
| **Private** | Only the people added to the project, and the site's admins | No access |
| **Limited** | Everyone on the site, as viewers | Members of the organization have a viewer role |
| **Open** | Everyone on the site, as members who can change things | Members of the organization have an editor role |

GroundUp provides this as the **implicit role** of a scope: "every member of the scope above has role R here". It is set on a workspace's (or a child organization's) **Access** page. Nobody is added to the workspace for it, and nobody appears on its **Members** page because of it.

Five rules, each shown by a step below:

1. **Members of the scope above get the role.** A member of My Test Org (an Active membership there, or a role that counts there) holds the workspace's implicit role. Someone outside My Test Org gets nothing (10.5).
2. **Explicit roles add to it, and a Deny still wins.** Someone added to the workspace with another role has both. If one of their roles denies a permission, they do not have it, whatever the implicit role allows (10.4).
3. **The Members page lists explicit members only** (10.3).
4. **Changes apply on the next page.** Making a workspace private, or changing its role, takes effect on the next request; nobody signs in again (10.8).
5. **Removing someone from the workspace does not shut them out** while they are a member of My Test Org and the workspace has an implicit role. Jira works the same way: you cannot keep one site member out of a Limited project (10.7).

Admins above see every workspace, private ones included: Alice is Tenant Admin of My Test Org, so she can open and manage all of them.

### 10.1 Roles for the workspaces (Alice)
1. As Alice, in My Test Org, **Policies** › **New policy** `Workspace readers` with `settings.read`, **Save**. **New policy** `Workspace editors` with `settings.read` and `settings.manage`, **Save**. **New policy** `No settings`: add `settings.read`, then click **Deny** on its row (a red **Deny** chip), **Save**.
2. **Roles** › **New role** `Viewer`, **People in each workspace under My Test Org**, **Create**, **Attach policy** › Workspace readers. The same for `Editor` (Workspace editors) and `Settings blocked` (No settings).
   **Why:** the Access page offers only roles given in workspaces. The settings permissions make the difference visible: a Viewer can read a workspace's settings, an Editor can change them.

### 10.2 Three workspaces with three kinds of access (Alice)
1. **CHANGE** › **New workspace** `Alpha`. Then `Beta` and `Gamma` the same way (go back to My Test Org first).
2. In **Alpha**: the navigation now has **Access** (it is shown in workspaces and child organizations, not in My Test Org itself). Open it. **Expected:** "Access to Alpha", the note "Private: only the people on Alpha's Members page, and the Admins of My Test Org and above, can open Alpha", and the choice **Members of My Test Org: No access (private)**. Leave it.
3. In **Beta**, **Access** › choose **Viewer**, **Save**. **Expected:** "Every member of My Test Org has the Viewer role in Beta, without being listed on Members."
4. In **Gamma**, **Access** › choose **Editor**, **Save**. **Expected:** the same note with Editor.
5. In **Alpha**, **Members** › **Add members** › Bob, role **Editor**. In **Beta**, **Members** › **Add members** › Carol, role **Settings blocked**.
   **Why:** Alpha is private, so Bob gets in only because he is added. Carol is added to Beta to show that a Deny wins (rule 2).

| Workspace | Members of My Test Org get | People added |
|---|---|---|
| Alpha | nothing (private) | Bob, Editor |
| Beta | Viewer | Carol, Settings blocked |
| Gamma | Editor | nobody |

### 10.3 What Bob sees (Bob)
1. As Bob, **CHANGE**. **Expected:** under My Test Org, Alpha, Beta and Gamma. Search `Gamma`: it is found.
2. Open **Alpha** › **Settings** › **Count**. **Expected:** under **Here: Alpha** a field he can change. **Rule:** his explicit Editor role.
3. Open **Beta** › **Settings** › **Count**. **Expected:** the value with "you cannot change it here", no field. **Rule 1:** he is not a member of Beta, but as a member of My Test Org he has Beta's Viewer role.
4. Open **Gamma** › **Settings** › **Count**. **Expected:** a field he can change. **Rule 1**, with Gamma's Editor role.
5. Open **Beta** › **Members**. **Expected:** "Permission needed", and "You have the Viewer role in Beta as a member of My Test Org. It does not include auth.members.read. For more, ask for a role in this workspace." Viewer allows only `settings.read`, so Bob can open Beta but not its member list.
6. As Alice, Beta › **Members**. **Expected:** Carol (and Alice, its creator), not Bob. **Rule 3:** the Members page lists explicit members only. Bob is not listed, although he can open Beta through the implicit Viewer role.

### 10.4 What Carol sees (Carol)
1. As Carol, **CHANGE**. **Expected:** Beta and Gamma under My Test Org, not Alpha. Search `Alpha`: nothing. **Why:** Alpha is private and she was not added to it.
2. Open **Beta** › **Settings**. **Expected:** she cannot read them ("Permission needed"). **Rule 2:** as a member of My Test Org she has Viewer, which allows `settings.read`, but her Settings blocked role denies it, and a Deny wins.
3. Open **Gamma** › **Settings** › **Count**. **Expected:** a field she can change.

### 10.5 Someone outside the organization
Sign in as anyone who is not a member of My Test Org (for example a person who signed up with their own organization in Part 3). **CHANGE** and search `Gamma`. **Expected:** nothing. Opening Gamma's address shows "You can't open this". **Rule 1:** the implicit role reaches only the members of the scope above.

### 10.6 Why someone has a permission (Alice)
1. In **Gamma**, **Members** › **Add members** › Carol, role **Editor**. **Expected:** Carol is now listed in Gamma.
2. Click Carol › **View effective permissions**, search `settings.read`. **Expected:** two sources: "Allowed by policy Workspace editors (role Editor, Gamma)" from her explicit role, and "Allowed by policy Workspace editors (role Editor as a member of My Test Org, Gamma)" from the implicit one.
   **Why:** the explanation says where each grant comes from, so you can see why someone can open a workspace they were never added to.

### 10.7 Removing someone who still has access (Alice)
In **Gamma**, **Members** › Carol › **Remove from Gamma**, confirm. **Expected:** Carol leaves the list, and the page says "{Carol's name} is no longer a member of Gamma, but can still open it as a member of My Test Org (see Access)." As Carol, Gamma › **Settings** › **Count** still has a field. **Rule 5.**

### 10.8 Making Beta private (Alice, then Bob and Carol)
1. As Alice, Beta › **Access** › **No access (private)**, **Save**. **Expected:** the note says Private.
2. As Bob, reload. **CHANGE**. **Expected:** Beta is gone; opening its address shows "You can't open this". **Rule 4:** no sign-in needed; his next request is refused.
3. As Carol, **CHANGE**. **Expected:** Beta is still there: she was added to it. Her Settings blocked role still applies there.

### 10.9 Removing Bob from the organization (Alice)
1. As Alice, in **My Test Org**, **Members** › Bob › **Remove from My Test Org**, confirm.
2. As Bob, reload. **Expected:** Gamma is gone (he was there only as a member of My Test Org), and so is Alpha (his membership there hung under his membership of My Test Org and ended with it).

### What each person could do (10.2 to 10.5)

| | Alpha (private) | Beta (members are Viewers) | Gamma (members are Editors) |
|---|---|---|---|
| **Alice** (Tenant Admin) | opens, changes | opens, changes | opens, changes |
| **Bob** (member; Editor in Alpha) | changes (his own role) | reads, cannot change | changes |
| **Carol** (member; Settings blocked in Beta) | cannot see it | opens, cannot read settings (the Deny wins) | changes |
| **Someone outside My Test Org** | nothing | nothing | nothing |

---
## Parts to Come

| Part | Story | Page |
|---|---|---|
| 4 | GU-88 | Setup wizard (placeholder above) |
| 11 | GU-92 | Sample data |
| 12 | GU-93 | Diagnostics |

---

## Troubleshooting

| Problem | Solution |
|---|---|
| Keycloak's verification email bounces ("Address not found") for an address like `name+alice@yahoo.com` | Yahoo does not accept plus addresses. Use Gmail plus addresses (`name+alice@gmail.com`), or turn off **Verify email** in the realm (the API guide's 13.7) and use the `@example.com` test users; invitations go to the Mailbox either way. Delete the half-registered user in Keycloak before retrying |
| Keycloak says "Invalid parameter: redirect_uri" | Add the three port 5173 URIs (Before You Start, step 4) |
| `dotnet ef database update` fails with "relation ... already exists" on a database from before GU-115 | The migrations were squashed. Reset once (Before You Start, "After GU-115, reset once") |
| The browser opened before the API was ready, and the page says the API is not reachable | Reload once the API's console shows "Now listening on" |
| `npm run dev` fails with "Port 5173 is in use" | Another dev server is running. Stop it; the port is fixed because Keycloak only accepts that address |
| After signing in, the banner still says "Not signed in" | You signed in through Swagger on port 5000. Use Swagger on port 5173 (step 1.3.1) so the cookie is set for the web app |
| A page you added goes to the API instead of the app | Its path starts with a proxied prefix; see the rules in README.md |
