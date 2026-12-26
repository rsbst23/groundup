# Sample Web App — Testing Manual

A script for testing GroundUp by hand through the sample web app. Each page story (GU-88 to GU-97) adds its part. The API guide, [MANUAL_TESTING.md](../../.kiro/specs/phase-10c-auth-dispatcher/MANUAL_TESTING.md), stays as the Swagger and API reference; this manual replaces it part by part as the pages arrive.

Each part says who you are, what state you start in and what state you leave behind.

---

## How to Use This Guide

### Running this guide with an agent (Claude in Chrome)

An agent that drives this browser can run the guide. These rules are for it.

- **⏸ Ask the person** marks a step the agent cannot do from the browser: a terminal command, a script, starting, stopping or restarting the app, a file on disk, the API's console window. At a ⏸, stop, tell the person exactly what to do (quote the step), and wait until they say it is done; then go on. Ask the same way for anything else you cannot do (resizing the window, for example).
- **Before a part,** check its **Prerequisites**. Build what is missing with the recipes S1 to S5, in the browser. For S0, open http://localhost:5000/health and http://localhost:5173; if either does not answer, ⏸ and ask the person to start the stack (Before You Start).
- **One person at a time.** You work in one browser window with one set of cookies, so you cannot open a private window. Where a step goes on "as Carol" (or "in a private window") after steps as Alice: account menu › **Sign out** (it ends the Keycloak session too), then **Session** › **Sign in and ask for my password** as Carol. Sign out again to switch back. No step needs two people signed in at the same moment.
- **Passwords.** These are test accounts on this machine's dev stack, with the passwords in the table below; the Keycloak console (http://localhost:8080) is `admin` / `admin`. If you will not type a password, ⏸ and ask the person to sign in for you, then go on.
- **New accounts.** Register them at Keycloak as the step says: password `Test123!` unless it gives one, first name the person's name in the step (Dana, Erin) and last name `User` (Dana User); for an account the step does not name, the organization's first word (Log User for Log Org). If an email or an organization name is taken from an earlier run, add the date and time to it (`robertsbeck1979+dana-0319-1530@gmail.com`, `Acme 0319 1530`) and use that name for the rest of the part.
- **Copy and paste.** "Copy" means read the value on the page and keep it; type it where the step pastes it.
- **The Keycloak console.** If a console page will not open, read or change the same thing through Keycloak's admin REST API (`http://localhost:8080/admin/realms/{realm}/clients?clientId={id}`), signed in as `admin` / `admin`, and say so in the report.
- **New tabs.** "Ctrl-click" opens a link in a new tab; if that does not work, open the link's address in a new tab.
- **Expected** lines are what to check. When the page differs, note what it shows, word for word, with the error panel's code and correlation ID. Do not change the app, its data or its settings beyond what the steps say.
- **A step fails:** note it and go on with the steps that do not need it; if the rest of the part needs it, ⏸ and ask.
- **Optional steps,** and steps that wait more than a few minutes, may be skipped; say so in the report.
- **Record the result:** instead of editing the file a part names, end each part with a short report: every step with **pass**, **fail** (what differed) or **skipped** (why). The person records it.

### The test users

The same people as the API guide.

| Name | Email | Password | Role in this script |
|---|---|---|---|
| **Sam** | `robertsbeck1979+admin@gmail.com` | `Admin123!Admin` | The system administrator (System Admin), created by the setup wizard's first-admin step. |
| **Alice** | `robertsbeck1979+alice@gmail.com` | `Test123!` | Founds `My Test Org`; its Tenant Admin. |
| **Bob** | `robertsbeck1979+bob@gmail.com` | `Test123!` | A regular member. |
| **Carol** | `robertsbeck1979+carol@gmail.com` | `Test123!` | Has no account until Alice invites her. |

Parts 1 and 2 need a user who already exists (any user from the API guide); Part 3 creates Alice and Bob from scratch; Part 5 creates Carol through an invitation.

### What state you are in after each part

| Part | What it tests | You end as |
|---|---|---|
| 1 | The scaffold: layout, the shell, errors, the developer tools' **Requests**, CSRF | signed in, as you started |
| 2 | Returning to the app after sign-in (`returnUrl`) | signed in |
| 3 | Sign-in, session and organizations (the API guide's Parts 2 to 10 and 14.1 to 14.3) | Alice, in My Test Org |
| 5 | Members, invitations and join links (the API guide's Parts 15 and 16) | Bob, in My Test Org |
| 7 | Scoped access: child organizations, projects, roles given below, System members (GU-105; scripted in e2e/) | Sam, at System |
| 8 | Each tab in its own scope: two projects and two organizations side by side, the default scope (GU-112; scripted in e2e/) | Sam, at System |
| 9 | Settings: values at each scope, overrides, reading below, System values, the definitions (GU-91; scripted in e2e/) | Sam, at System |
| 10 | Implicit access: private and open projects, who sees what and why (GU-116; partly scripted in e2e/) | Alice, in My Test Org |
| 11 | Addresses and the shell: links in new tabs, project keys, an organization on its own host, System on any host (GU-117; scripted in e2e/) | Alice, in My Test Org |
| 15 | Logs and traces: a request by its correlation ID in the dashboard and the log file, a sign-in's trace through Postgres and Keycloak, two tabs' scopes (GU-123) | the founder, in Log Org |
| 16 | Enterprise organizations: a company creates its own (self-service), its first admin accepts on its address and connects the company's sign-in (`corp-idp`) in the realm's console, staff sign in and work, invited people only, a removed member, linked accounts, a leaver; Sam's way (GU-69; scripted in e2e/) | Olive, on the shared address |
| 17 | Sign-in keys: the keys the API signs in to Keycloak with, PAR, Rotate now, importing a key, repairing the clients, the provisioning key (GU-143; scripted in e2e/) | Sam, at System |

### Running one part on its own

Every part starts with a **Prerequisites** block: the least state it needs and the quickest way to get there, so a part can be run alone instead of after every part before it. The block names the setup recipes below (S0 to S5) and any data of its own. Parts are not independent of each other's *results*: a block says when a step needs an earlier step of the same part, and how to start halfway.

- **Names matter, people do not.** The steps name people (Alice, Dana) for their position in the story: the founder of an organization, a plain member. Any account in that position works. But use the organization and project names the part uses (`My Test Org`, `Web Store` with key `WS`), because the **Expected** lines quote them and the addresses contain them.
- **Two people:** sign out and sign in as the other person (the agent rules above). By hand you can also keep the second person in a private window or another browser profile, so both stay signed in; one browser holds one Keycloak session.
- **Keycloak's email check:** if Keycloak asks to verify an email address on registration, the email is in Mailpit (http://localhost:8025), unless your `.env` points Keycloak at a real SMTP server (then see Troubleshooting).
- **Scripted parts:** a part with an `e2e/*.spec.ts` can also be run whole with `npx playwright test e2e/{spec}` (it creates its own people); its prerequisite is S0 only.

#### Setup recipes

| Recipe | What you get | Steps |
|---|---|---|
| **S0** The stack | Postgres, Keycloak and Mailpit running, the setup wizard done (Sam, `robertsbeck1979+admin@gmail.com` / `Admin123!Admin`, a System Admin), the API on http://localhost:5000 and the web app on http://localhost:5173 | Before You Start, steps 1 to 3 (a reset only if you want an empty database). **Check:** http://localhost:5000/health answers HTTP 200 and http://localhost:5173 opens. |
| **S1** A founder with an organization `{Org}` | A person who is Tenant Admin of a new organization, in it | Signed out, open http://localhost:5173: Keycloak's sign-in opens. **Create an account** and register (first name the person's name, last name `User`). On **Create your organization**, **Name** `{Org}`, **Create organization**. **Check:** the switcher shows `{Org}`. |
| **S2** A plain member of `{Org}` | A second person in `{Org}` with the role `Member` and no other rights | As the founder: gear › **Roles** › **New role** `Member`, **People in {Org}**, **Create** (skip if it exists). Gear › **Join links** › **Create link**, role **Member**, **Copy**, **Done**. Account menu › **Sign out**, open the link, **Join**, and register a new account (first name the person's name, last name `User`). **Check:** "You joined {Org}". Sign out and back in as the founder when the part goes on as them. (A join link needs no Mailbox; Parts 5 and 13 use invitations because they test them.) |
| **S3** A project `{Name}` with key `{KEY}` | A Private project in `{Org}` whose Project Admin is the founder | As the founder: sidebar › **Create project**, **Project name** `{Name}`, **Key** `{KEY}` (or the suggestion when the part does not name one), **Create**. **Check:** the address ends `/projects/{KEY}/issues`. |
| **S4** A member in a project | The S2 member listed on the project's **Members** page with a role there | As the founder, in the project: **Project settings** › **Members** › **Add members**, tick the member, pick the role the part names (or any), **Add 1 person**. |
| **S5** A second organization `{Org2}` | Another organization the founder belongs to | As the founder: the organization switcher › **Create an organization**, **Name** `{Org2}`, **Create organization** (the tab opens it; switch back with the switcher). |

### Words used

- **Top bar:** the sidebar toggle (also Ctrl [), **Project Tracker** (to the organization's **For you** page), the **organization switcher** (`Organization: My Test Org`, or `System`: your organizations, **Create an organization**, and **System** for System Admins), **Create** (a new issue, GU-92; disabled outside an organization), then the **developer tools** button (development only), the gear and the **account menu**.
- **Gear** (**Settings**, as Jira's): **Personal settings** (everyone signed in), **Organization settings** (in an organization, for people who may open one of its pages that needs a permission, GU-166), and **System administration** (System Admins).
- **System administration:** System's settings area, marked by an amber band, with **Back to your work** (the organization this tab was last in, when there is one): **Organizations**; **People and access** (**Members**, **Roles**, **Policies**); **Configuration** (**Settings**, **Setting definitions**, **Sign-in keys**); **Activity** (**Audit log**, **Events**).
- **Personal settings:** one page, **Profile** (**Profile and sessions**, `/session`): your name and email, this tab's scope and your **Default scope** with **Make this my default**; below it your organizations (**Switch**, **Leave**) and the sign-out buttons.
- **Organization settings:** a settings area, as Jira's. Its menu takes the sidebar's place, with **Back to {organization}** at the top and the pages in groups: **Organization** (**Sign-in** in an enterprise organization, **Projects**), **People** (**Members**, **Invitations**, **Join links** in a standard organization, **Access** in a child organization), **Access control** (**Roles**, **Policies**), **Configuration** (**Settings**), **Activity** (**Audit log**, **Events**). Only the pages you may open are listed; a page opened by its address that you may not open says which permission it needs.
- **Search** (GU-169, as Jira's): the box in the top bar (an icon below about 1100px), or `/` (outside a field) or Ctrl K (Cmd K on a Mac, from anywhere). Before you type it shows your **Recent** projects and **Pages** (For you, Projects). Typing finds **Issues** in every project you may open (by key in any case, `WEB-12`, by a number alone, `12`, or by title; the project's current key only), **Projects** (by name or key) and **Pages** you may open (for example `members`, `audit`; a page you may not open is not found). Each group shows 5, then **View all issues** or **View all projects**. Up and Down, Home and End move through the rows (they wrap), **Enter** opens the highlighted row, **Escape** closes. Enter with nothing found, and View all issues, open the project's issues with your text inside a project, else the **Search results** page (`/{org}/search?q=`): the matching issues in a list you can sort and page. Not on System pages. The Projects page also takes `?q=` (the text starts in its search).
- **Account menu** (your initials): who is signed in, **Profile and sessions** (the Session page), **Theme** (Light, Dark, System), **Sign out** (this app and Keycloak; then "You are signed out.").
- **Sidebar:** work in the organization: **For you**, **Recent** and **Starred**, and **Projects**: your starred projects first (a small star), then the ones you opened last, 5 in all, **+** (create a project), **•••** (**View all projects**), and a **•••** on each project with **Star project** / **Remove star**, and **Project settings** for those who may change it.
- **Stars** (GU-122, as Jira's): a star button beside a project's name in its header (**Star project** / **Remove star**), on each row of the Projects page (**Star {project}**), and in the sidebar's **•••**. Stars are kept on the server, per person and organization, up to 100. The **Starred** page lists them oldest first, each with **Remove star from {project}**. A project you can no longer open, or that was deleted, leaves the list.
- **Recent** (GU-122, as Jira's): the projects and issues you opened lately, kept in this browser (per person and organization), newest first, 20 of each, with **Viewed {time ago}**. Opening an issue's page or its side panel puts it first. **Clear recent** (after a confirmation) empties it, the sidebar's recent projects and quick search's **Recent** group. Something you can no longer open leaves the list.
- **A project's header:** on its pages, the breadcrumb **Projects › {project}**, its name and key, **Project actions** (**•••**: **Project settings** for those who may change the project, and **Delete project…**), and the **Issues** tab.
- **Project settings:** the project's settings area, in the sidebar's place, with **Back to {project}**: **Details** (name, key, description, who can open it, delete), **Areas**, **Members**, **Access** (the framework's page: a role of your choice for the organization's members), **Roles**, **Policies**, **Settings** of that project.
- **Addresses:** an organization's pages are `/{slug}/…` (`/my-test-org/admin/members`), a project's `/{slug}/projects/{KEY}/…` (`/my-test-org/projects/WS/issues`), System's `/system/…`. The address is the tab's scope: two tabs can be in two projects. On an organization's own host (`my-test-org.localhost:5173`) the slug is left out.
- **Developer tools** (development only): the top bar's button with the request count opens a panel: **Requests** (the app's recent API calls with headers and bodies), **Setup**, **Diagnostics** and **Mailbox**.
- **Projects** are a scope level below the organization (level key `project`). The built-in role is **Project Admin**.

"Gear › **Roles**" (or any organization page) means the gear's **Organization settings**, then **Roles** in its menu. "**Project settings** › **Members**" means a project's **Project actions** › **Project settings**, then **Members** in its menu. "Open **Members**" means the organization's in an organization, and the project's on a project's page.

---

## Before You Start

⏸ **This section is for the person** (a terminal and Kiro). An agent checks S0 instead, and asks the person to do this when the stack does not answer.

Keycloak and Mailpit need no manual setup: the realm, both clients, the redirect URIs and the email settings come from `apps/ProjectTracker/keycloak/realm.json`. See `apps/ProjectTracker/keycloak/keycloak.md`. The dev names are Project Tracker's: database `project_tracker`, realm `project-tracker`, clients `project-tracker-app` and `project-tracker-admin`.

1. **A fresh environment** (the first time, or to start again from empty), from the repo root with the app stopped:
   ```powershell
   .\scripts\dev-reset.ps1
   ```
   It asks first, then deletes the Postgres and Keycloak volumes (every organization, user and setting, and the Keycloak users), starts fresh containers (Postgres, Keycloak, Mailpit and the Aspire Dashboard), and waits for Postgres. The API applies the migrations when it starts (step 2). Add `-Force` to skip the question. The dashboard (http://localhost:18888) shows the API's logs and traces; the same log lines go to `apps/ProjectTracker/logs/` (Part 15).
2. **Start the API and the web app.** In Kiro, pick **API + Web app** in the Run and Debug dropdown and press F5. The browser opens http://localhost:5173. If it opens before the API is ready, reload once. After a reset, the console reports Keycloak validation errors until step 3 has run; that is expected.
3. **Setup**, after a reset:
   ```powershell
   .\scripts\dev-setup.ps1
   ```
   It runs the setup wizard (Part 4) and creates the first admin, `robertsbeck1979+admin@gmail.com` / `Admin123!Admin`. Then restart the app (Shift+F5, F5). It also creates Olive Owner (`robertsbeck1979+owner@gmail.com` / `Owner123!Owner`, email verified) for Part 16; running it again only does that.
4. **Sign up the test users** (Part 3) after a reset.

**After GU-115, reset once:** the migrations were squashed into one per context and the dev names changed, so an older database or realm does not carry over. Remove the old containers and their data first (they hold ports 5432 and 8080), then run step 1:
```powershell
docker compose -p groundup down -v
```

**Keeping your data instead:** start the containers from `apps/ProjectTracker` with `docker compose -f docker-compose.yml -f docker-compose.keycloak.yml up -d` (this also recreates Keycloak when its mounted files change, which is how an existing environment gets `corp-idp`, Part 16). New migrations need nothing more: the API applies them when it starts (the app's, auth's and audit's, GU-104), before its seeders run.

---

## Part 1: The Scaffold

**Prerequisites**
- **Setup:** S0, and S1 with any organization name (1.1 needs an organization to land in; 1.5's success case needs its Tenant Admin).
- **Also:** for 1.5's error case, a session with no current organization: sign in as Sam (he belongs to none). 1.7 stops the API, so run it last.
- **Starting mid-part:** every step stands alone once you are signed in (1.3 needs you signed out first: 1.2).

**You end:** signed in as the user you chose.

### 1.1 Layout and navigation
1. Signed in, open http://localhost:5173/. **Expected:** your organization's **For you** page (`/{slug}/for-you`), the sidebar, and the organization's name in the top bar.
2. Click **Recent** and **Starred** in the sidebar. **Expected:** Recent lists the projects and issues you opened (or says they show there); Starred lists your starred projects (or says how to star one); the sidebar highlights the current page. Reload: the same page comes back.
3. Open the gear. **Expected:** **Organization: {name}** › **Organization settings**, and no Developer section (Setup, Diagnostics and Mailbox are in the developer tools). Open **Members** and add `?sort=email` to the address. **Expected:** sorted by email. Then `?page=abc`. **Expected:** the first page.
4. Open http://localhost:5173/nope/admin/nothing. **Expected:** "Page not found" with a link to For you.

### 1.2 Signed out
1. Account menu › **Sign out** (if signed in). Keycloak signs you out and returns you to the app.
2. **Expected:** "Not signed in" on the page, and the top bar shows **Sign in**.

### 1.3 Sign in
1. Click **Sign in** in the top bar and sign in at Keycloak. Its address has only `client_id` and `request_uri`: the app sent the rest of the sign-in to Keycloak first (PAR, Part 17.2), including the address to come back to, the web app's host (`http://localhost:5173/auth/callback`).
2. **Expected:** you are back in the app. If you belong to several organizations, the **Choose an organization** dialog is open; pick one.
3. Without the app (Swagger on port 5173, `POST /auth/login` with no `returnUrl`, open `redirectUrl`), the sign-in ends on the callback's JSON instead, as for API clients.
4. Account menu › **Profile and sessions**. **Expected:** **Profile** with your email. Developer tools › **Session**: the current organization (or none if you have several and have not chosen one), your roles, and "Token expires … (in m:ss)" counting down.

### 1.4 The developer tools' Requests
1. Open the developer tools (the top bar's button with the request count), **Requests**. **Expected:** `GET /auth/me` and `GET /auth/me/tenants` with status 200 and durations. Select one to see its headers and bodies.
2. Rows marked **cancelled** are calls the app cancelled itself (in development React renders pages twice). They are not errors.
3. **Clear** empties the list; **Copy as JSON** copies it.

### 1.5 An error, with its code and correlation ID
1. Developer tools › **Diagnostics** (the checks that were on Home), click **Call a tenant endpoint (GET /api/members)**.
2. **Expected**, depending on the session:
   - with a current tenant and the TenantAdmin role: "GET /api/members succeeded"
   - with no current tenant: an error panel with **HTTP 403**, the code **PERMISSION_REQUIRED** ("You need the permission auth.members.read."), and a correlation ID with a copy button. Without an organization the session holds no permissions, so the permission check refuses first.
3. For the error case: copy the correlation ID and find the same ID on the call in the developer tools' **Requests** and in the sample API's log: the dashboard (http://localhost:18888, **Structured logs**, Part 15).

### 1.6 A cookie POST without manual CSRF
1. On **Diagnostics**, click **Send a cookie POST (POST /auth/refresh)**. **Expected:** "POST /auth/refresh succeeded (the CSRF token was sent)".
2. In the developer tools' **Requests**:
   - `GET /auth/csrf` came first; its response body shows `{ "token": "***" }`
   - `POST /auth/refresh` has `"x-csrf-token": "***"` in its request headers
   The real value never appears in the panel.
3. Click the button again. **Expected:** no new `GET /auth/csrf` (the token is reused).

### 1.7 The API is not running
1. ⏸ **Ask the person:** stop the app (Shift+F5 stops both), then start only the web app: in a terminal, `cd apps/ProjectTracker/ProjectTracker.Web` and `npm run dev`. Open http://localhost:5173.
2. **Expected:** "The sample API is not reachable", with an error panel and a **Reload** button.
3. ⏸ **Ask the person:** stop it (Ctrl+C) and start both again with F5.

**Record the result** (date, and anything that did not match) in `.kiro/specs/phase-10t-web-scaffold/tasks.md`, task 4.4.

---

## Part 2: Returning to the App After Sign-In (GU-87)

A sign-in comes back to the page it started from. Behind the scenes the app sends `returnUrl=/sign-in?next=<page>`, the callback redirects to the sign-in page with the outcome, and the sign-in page continues to `next` (GU-167). Signed out, a page that needs a session goes straight to Keycloak's sign-in, as Jira does; the app's own sign-in page shows only after a sign-out or a sign-in that did not complete.

**Prerequisites**
- **Setup:** S0, and S1 (a person with exactly **one** organization; the steps use the slug `my-test-org`, so name it `My Test Org` or use your slug).
- **Starting mid-part:** each step stands alone. 2.2 and 2.3 use Swagger on port 5173 (http://localhost:5173/swagger).

**You end:** signed in.

### 2.1 Back on the page you started from
1. Account menu › **Sign out** (it signs out everywhere, so Keycloak asks for the password).
2. **Expected:** "You are signed out." on a small page of its own (no top bar), with **Sign in**, **Sign in with a different account** and **Sign in and ask for my password**. Wait a few seconds: it stays there (a sign-out never signs straight back in).
3. Open your organization's Members with a sort in the address: `/my-test-org/admin/members?sort=email` (your organization's slug instead of `my-test-org`). **Expected:** Keycloak's sign-in at once, in Project Tracker's look. Sign in.
4. **Expected:** you land on `/my-test-org/admin/members?sort=email`, sorted by email, signed in. In the browser history there is no extra entry for the sign-in page (Back goes to the page before Members).

### 2.2 A return URL that is not a path on this site
The app never builds one, so check the API directly: in Swagger on port 5173, run `POST /auth/login` with **returnUrl** `https://example.com`.
**Expected:** `400` with `"errorCode": "INVALID_RETURN_URL"`. `//example.com` and `/auth/callback` are refused the same way.

### 2.3 An error comes back to the app too
1. In Swagger on port 5173, run `POST /auth/login` with **returnUrl** `/sign-in` and copy `redirectUrl`.
2. Run `POST /auth/login` again the same way. That starts a second sign-in, and the browser now holds the second one's state cookie instead of the first's.
3. Open the **first** `redirectUrl` in a new tab and sign in. **Expected:** the sign-in page with "The sign-in did not complete: CSRF_STATE_MISMATCH", an explanation, **Sign in** and **Try a different account**, and it does not go to Keycloak by itself: the browser that finishes a sign-in must be the one that started it. Close the tab.

### 2.4 Crafted values are ignored
1. Signed out, open http://localhost:5173/sign-in?result=hacked&error=%3Cb%3Ehi%3C%2Fb%3E&next=https%3A%2F%2Fexample.com.
2. **Expected:** "You are signed out." and no other message, and you are not sent anywhere. Values that do not match the known forms are dropped.

---

## Part 3: Sign-In, Session and Organizations (GU-89)

The API guide's Parts 2 to 10 and 14.1 to 14.3, from the browser. Same people, same order, same states; run them once, in order, from a clean start.

**Prerequisites**
- **Setup:** S0 only. The part creates its own people and organizations.
- **Also:** `robertsbeck1979+alice@gmail.com` (Alice) and `robertsbeck1979+bob@gmail.com` (Bob) must not exist yet. ⏸ **Ask the person** for a fresh reset, or the API guide's "Resetting a Test User" for both ([MANUAL_TESTING.md](../../.kiro/specs/phase-10c-auth-dispatcher/MANUAL_TESTING.md), including deleting them in Keycloak). `default-tenant-slug` must be empty (⏸ the person: the API guide's Recipe 3 with `''`, then restart the app).
- **Starting mid-part:** 3.1 to 3.9 build on each other; run them in order. 3.10 alone needs only S1 (any founder, signed in with a password).

**Where things are:**
- **Signing in (GU-167):** signed out, http://localhost:5173 goes straight to Keycloak's sign-in, in Project Tracker's look; a new account is made there with **Create an account** (Keycloak's Register page). The app's sign-in page (`/sign-in`) shows "You are signed out." after a sign-out, with **Sign in**, **Sign in with a different account** and **Sign in and ask for my password**.
- **Create your organization** (`/welcome`, GU-167): where a signed-in person with no organization lands, and the switcher's **Create an organization**: your organizations (links), **Name** with its address, **Create organization** (it opens the new organization), and **Create an enterprise organization** when allowed.
- **Profile and sessions** (`/session`): **Profile**, your organizations (**Switch**, **Leave**), and the two sign-out buttons.
- **Top bar:** the account menu's **Sign out** (everywhere: the app and Keycloak) and **Profile and sessions**.
- **Session details** (developer tools › **Session**, GU-166): your user id, the current organization, roles, the token's times and countdown, and **Refresh token**. The top bar shows the organization the tab is in; the organization switcher lists the others.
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
1. Signed out, open http://localhost:5173. **Expected:** Keycloak's **Sign in** page. Click **Create an account**.
2. Register `robertsbeck1979+alice@gmail.com` / `Test123!`, first name `Alice`, last name `User` (verify the email if Keycloak asks).
3. **Expected:** **Create your organization** (no organization yet). **Name** `My Test Org`, **Create organization**.
4. **Expected:** My Test Org's **For you**. Session details: email `robertsbeck1979+alice@gmail.com`, current tenant **My Test Org**, role **TenantAdmin**. On **Session**, **Your organizations** lists My Test Org as current.

### 3.2 Alice logs in (one membership)
1. Account menu › **Sign out**, then open `/my-test-org/admin/members`. Keycloak asks at once: sign in as Alice.
2. **Expected:** you land back on **Members** of My Test Org (top bar), with no picker.

### 3.3 Second organization and the picker
1. Switcher › **Create an organization**: `Second Org`, **Create organization**. **Expected:** Second Org's **For you** (creating opens it). Switch back to **My Test Org** with the switcher. On **Session**, Your organizations: two, My Test Org current.
2. Refusals: an empty name cannot be submitted; a name over 200 characters shows "At most 200 characters".
3. Account menu › **Sign out**. Open `/my-test-org/admin/members` and sign in as Alice at Keycloak.
4. **Expected:** you land on **Members** with the **Choose an organization** dialog open, listing both, **neither marked current** (the session has no current organization yet; the dialog marks the token's own organization, not the one the address names). Behind it the members of My Test Org: the address names the organization.
5. Click **Not now**. **Expected:** the dialog closes. Account menu › **Profile and sessions**: no current organization. (**Diagnostics** › **Call a tenant endpoint** gives `403 PERMISSION_REQUIRED` for `auth.members.read` now: without an organization you hold no permissions.)
6. On **Session**, **Switch** to **My Test Org**. **Expected:** the tab goes to My Test Org's **For you** page (switching takes you to the organization). Open **Session** again: Session details show My Test Org and TenantAdmin. **Diagnostics** › **Call a tenant endpoint** succeeds.
7. On **Session**, **Switch** to Second Org and back (each time the tab lands on that organization's **For you**; open **Session** again). Each time Session details and "current" follow; the sign-in time in Session details does not change.

### 3.4 The last TenantAdmin cannot leave
1. On **Session**, **Leave** on **Second Org**, and confirm.
2. **Expected:** an error panel: **HTTP 403**, **LAST_ADMIN**, "You are the only TenantAdmin of this organization…". Both organizations are still listed.

### 3.5 Simple sign-up through the default tenant (Bob)
1. ⏸ **Ask the person:** set the default tenant to `my-test-org` (the API guide's Recipe 3) and restart the app (Shift+F5, F5).
2. Account menu › **Sign out** (Alice's Keycloak session must end, or Keycloak refuses to register someone else).
3. On "You are signed out.", **Sign in**, then Keycloak's **Create an account**. Register `robertsbeck1979+bob@gmail.com` / `Test123!`, first name `Bob`, last name `User`.
4. **Expected:** signed in; current tenant **My Test Org**; **no roles**; one organization, standard, current.

### 3.6 A member leaves (Bob)
1. On **Session**, **Leave** on **My Test Org**, and confirm.
2. **Expected:** Session details show no current tenant and no roles; **Your organizations** is empty. No picker opens (it only opens after a sign-in). **Diagnostics** › **Call a tenant endpoint** gives **403 PERMISSION_REQUIRED** (`auth.members.read`).
3. Optional, by hand: the API guide's 7.3 (database) and 7.4 (a saved token stops working) still need Swagger, curl and SQL. An agent skips it.

### 3.7 Rejoining through the default tenant (Bob)
1. Account menu › **Sign out**, then **Sign in** as Bob.
2. **Expected:** current tenant **My Test Org**, no roles. (The API guide's Part 8 step 5 checks in the database that the same membership row was reused.)

### 3.8 Nowhere to go (Bob)
1. On **Session**, **Leave** My Test Org.
2. ⏸ **Ask the person:** clear the default tenant (Recipe 3 with `''`) and restart the app.
3. Account menu › **Sign out**, then **Sign in** as Bob.
4. **Expected:** **Create your organization** (with no organizations you land there, whatever page you started from). No current tenant, no roles, no organizations.

### 3.9 Creating an organization from a tenantless session (Bob)
1. On **Create your organization**, **Name** `Tenantless Org`, **Create organization**. **Expected:** Tenantless Org's **For you**.
2. **Expected:** current tenant **Tenantless Org**, role **TenantAdmin**; **Diagnostics** › **Call a tenant endpoint** succeeds.

### 3.10 Forced sign-in and the session times (Alice)
1. Account menu › **Sign out**, **Sign in** as Alice with the password, and choose **My Test Org** if asked. In Session details, note **Signed in at** and **Token expires**.
2. Wait 2 minutes. On **Session**, click **Sign out of this app** (Keycloak keeps its session), then **Sign in**. **Expected:** no Keycloak form (single sign-on), and **Signed in at** is the **same** time as in step 1; **Token issued** is later.
3. **Refresh token**. **Expected:** **Token issued** and **Token expires** move forward; **Signed in at** does not.
4. **Sign out of this app**, then **Sign in and ask for my password**. **Expected:** Keycloak shows the form; afterwards **Signed in at** is now.
5. (The API guide's 14.4, an old session asking for the password because of `max_age`, needs the session settings changed as SuperAdmin; it moves here with the settings pages, GU-91.)

**Record the result** in `.kiro/specs/phase-10t-web-session/tasks.md`, task 3.2.

---

## Part 4: Setup Wizard (GU-88)

**Prerequisites:** a reset without step 3 of Before You Start (the wizard runs only before the first admin exists).

The browser pages are not written yet (GU-88). Until then, `.\scripts\dev-setup.ps1` runs the wizard through the API (Before You Start, step 3); the API guide's Part 1 shows the same calls by hand. Parts are numbered by story, so Part 5 comes before Part 4 exists.

---

## Part 5: Members, Invitations and Join Links (GU-90)

The API guide's Parts 15 and 16, from the browser. The story continues from Part 3: Alice is TenantAdmin of My Test Org, and Bob is no longer a member of it.

**Prerequisites**
- **Setup:** S0, and S1 as Alice with `My Test Org` (the steps use the slug `my-test-org`). Then 5.1 (restart the app once, and the Member role).
- **People:** Carol must have no account yet: 5.3 and 5.4 register `robertsbeck1979+carol@gmail.com` through the invitation (any unused email works; use it throughout). Bob (5.8) is any account that is not a member of My Test Org, or a new one registered through the join link.
- **Starting mid-part:** 5.5 needs 5.4's used link; 5.10 needs Bob a member without admin permissions (5.8, or S2); 5.11 counts on the three members, two invitations and three join links of 5.3 to 5.9, but its steps work with any.

**Where things are:**
- **Members:** the organization's members, their roles (a chip per role, with why it is held when that is more than a manual grant), **Add role**, the chip's delete button, **Remove**.
- **Invitations:** **Invite**, and **Resend** and **Revoke** for pending and expired invitations.
- **Join links:** **Create link**, and **Regenerate** and **Revoke** for active links. A link is shown once, with **Copy link**.
- **Mailbox** (developer tools, development only): the invitation emails the API kept instead of sending them, with their links. It needs a signed-in user, so copy a link before signing out.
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
1. ⏸ **Ask the person** to **restart the app** (Shift+F5, F5), once, so the sample API seeds the accept URL: in Development it sets `auth.invitations.accept-url` to `http://localhost:5173/invite/{token}` when it is empty. If the web app runs on another port, change the setting through Swagger (the API guide's 15.1, step 3).
2. **A Member role**: Part 6.1, step 2 (Roles › New role). Skip it if it exists already.
3. **Optional: let Members see the member list** (for 5.10): Part 6.2 (the Member basics policy with `auth.members.read`, attached to Member).

### 5.2 The members list and the last-admin guard (Alice)
1. Open **Members**. **Expected:** Alice, Active, with the chip **TenantAdmin · Provisioning** (she got it by creating the organization).
2. Click the delete button on Alice's **TenantAdmin** chip. **Expected:** an error panel: **HTTP 409**, **LAST_ADMIN**. The chip stays.
3. Click **Remove** on Alice and confirm. **Expected:** the same **LAST_ADMIN** refusal.

### 5.3 Alice invites Carol
1. Open **Invitations** and click **Invite**. **Emails** `robertsbeck1979+carol@gmail.com`, role **Member**, no expiry. **Send invitation**.
2. **Expected:** the dialog shows a result table: `robertsbeck1979+carol@gmail.com`, **Invited**, and "The invitation was sent. In Development no email goes out: open the Mailbox page…". **Done**. The list shows the invitation, **Pending**, expiring in 7 days.
3. Open **Members**. **Expected:** Carol (`robertsbeck1979+carol@gmail.com`), **Pending**, chip **Member · Invitation**.
4. Open **Mailbox**. **Expected:** the email to `robertsbeck1979+carol@gmail.com` for My Test Org, role Member. Right-click **Open the invitation** and copy the link.
5. Several at once, and refusals: **Invite**, **Emails** `robertsbeck1979+carol@gmail.com` and `robertsbeck1979+dave@gmail.com` on two lines (commas work too), role **Member**, **Send 2 invitations**. **Expected:** Carol **Already invited**, Dave **Invited** ("1 of 2 invitations sent."). **Done**, then **Revoke** Dave's invitation. A text that is not an email address (`carol`) is named under the field and cannot be submitted; so are more than 50 addresses.

### 5.4 Carol accepts and registers
1. Account menu › **Sign out** (Alice's Keycloak session must end, or Keycloak refuses to register someone else).
2. Paste the link into the address bar. **Expected:** the **Invitation** page: "Join **My Test Org** as **Member**", with **Accept invitation** and **Sign in as someone else**. No sign-in was needed to see it.
3. Click **Accept invitation**. **Expected:** Keycloak's **registration** form with `robertsbeck1979+carol@gmail.com` filled in (Carol has no account). Register with `Test123!`, first name `Carol`, last name `User`.
4. **Expected:** back on the Invitation page: "You joined My Test Org", with **Session** and **Members** buttons. **Session** shows Carol in My Test Org with the Member role. The address no longer has `?result=…`.

### 5.5 An invitation works once
1. Reload the same link. **Expected:** "This invitation was already used." and no buttons.

### 5.6 Resend and revoke (Alice)
1. Account menu › **Sign out**, **Sign in** as Alice (choose My Test Org if asked).
2. **Invitations** → **Invite** `robertsbeck1979+nobody@gmail.com`, Member. In **Mailbox**, copy its link (link A).
3. Back on **Invitations**, **Resend** it. **Expected:** "A new invitation was sent… The old link no longer works." **Mailbox** now has a second email (link B).
4. Open link A. **Expected:** "This link is not valid." Open link B. **Expected:** "Join My Test Org as Member".
5. **Revoke** the invitation and confirm. **Expected:** status **Revoked**; **Members** no longer lists `robertsbeck1979+nobody@gmail.com`; link B now says "This was withdrawn by the organization."

### 5.7 The wrong account accepts an invitation (Alice)
1. **Invite** `robertsbeck1979+someone@gmail.com`, Member, and copy its link from **Mailbox**.
2. Still signed in as Alice, open the link and click **Accept invitation**. Keycloak asks for credentials (you are signed in with a different email); sign in as **Alice**.
3. **Expected:** the Invitation page shows **INVITATION_EMAIL_MISMATCH** ("The invitation was sent to a different email address…") with **Sign in as someone else**. Alice's session is unchanged.
4. Revoke the invitation afterwards (**Invitations** → **Revoke**).

### 5.8 A join link for Bob, and its maximum uses
1. As Alice, **Join links** → **Create link**: role **Member**, maximum uses `1`. **Expected:** the link dialog: `http://localhost:5173/join/…`, "This link is shown only now". **Copy link**, then **Done**. The list shows it **Active**, uses `0 / 1`.
2. Account menu › **Sign out**. Open the link. **Expected:** the **Join link** page: "Join **My Test Org** as **Member**".
3. **Join**, sign in as **Bob**. **Expected:** "You joined My Test Org"; **Session** shows Bob in My Test Org with Member.
4. Open the same link again. **Expected:** "This link has reached its maximum number of uses."

### 5.9 Regenerate, revoke, and an existing member (Alice)
1. Account menu › **Sign out**, **Sign in** as Alice. **Join links**: the first link shows **Used up**, `1 / 1`, with no actions.
2. **Create link**: Member, no maximum. Copy it (link C).
3. Open link C (still Alice) and **Join**. **Expected:** "You are already a member of My Test Org. Nothing changed." **Join links** still shows `0 / unlimited` (a member's visit is not counted).
4. **Regenerate** link C and confirm. **Expected:** a new link is shown once. Open link C: "This link is not valid."
5. **Revoke** the new link and confirm. **Expected:** status **Revoked**; opening it says "This was withdrawn by the organization."
6. **Members** lists Alice, Carol and Bob; Carol's chip is **Member · Invitation**, Bob's **Member · Join link**.

### 5.10 What a member without admin permissions sees (Bob)
1. Account menu › **Sign out**, **Sign in** as Bob.
2. Open **Members**. **Expected:** with the optional policy from 5.1, the list loads; **Add role**, **Remove** and the chips' delete buttons are disabled, and hovering names the permission (for example "Needs the permission auth.members.delete"). Without it: "Permission needed. You need the permission auth.members.read to see this page." The Requests panel shows no call to `/api/members` (GU-98).
3. Open **Invitations** and **Join links**. **Expected:** the same message with `auth.invitations.read` and `auth.joinlinks.read`, and no call to their endpoints.

### 5.11 Sorting, searching and filtering (Alice, GU-98)
After 5.9 there are three members, two invitations and three join links. Every list filters by column (GU-92B): a funnel next to a column's title opens its filter, and the active filters show as chips above the table. **Scripted:** `e2e/admin-lists.spec.ts` checks the Invitations status and the Members email filters on a fresh organization.
1. **Members**: click **Email**. **Expected:** sorted by email, the header shows an arrow, and the address bar has `?sort=email`. Click it again: `email desc`, reversed. Click **Name**: sorted by name.
2. Type `car` in **Search name or email**. **Expected:** about a third of a second after you stop typing, only Carol is listed and the address bar has `q=car`. Clear it: everyone is back.
3. Click the funnel next to **Status** (**Filter Status**), tick **Pending**, press **Escape**. **Expected:** "Nothing matches." (everyone has joined), the chip "Status: Pending" and `status=2` in the address. The chip's **×**: everyone is back.
4. **Filter Email**: type `carol`, **Escape**. **Expected:** only Carol, and the chip `Email: "carol"` (the API filters on the email of the member's user). **Filter Name**: type `bob` as well. **Expected:** "Nothing matches." (no one is both). **Clear filters**.
5. Press the browser **Back** button. **Expected:** the previous view (sort, search, filters) comes back. Refresh the page: the same view.
6. **Invitations**: **Filter Status**, tick **Revoked**. **Expected:** only the revoked invitation. Tick **Pending** too. **Expected:** the revoked and the pending ones; the chip "Status: Pending, Revoked". **Clear filters**. Sort by **Role**, **Expires**, **Created**.
7. **Join links**: **Filter Status**, tick **Used up**. **Expected:** only the first link. Untick it and tick **Revoked**: the revoked link. **Clear filters**. Type `mem` in **Search role**: links for the Member role.
8. **Rows per page** (under any of these lists) **50**. **Expected:** `pageSize=50` in the address; the list shows up to 50 rows.
9. Add `?page=9` to the Members address (`/my-test-org/admin/members?page=9`). **Expected:** the first page (the list moves back to the last page with rows).
10. Use `?sort=bogus&status=x` instead. **Expected:** the normal list: values the page does not understand are dropped, and fields the API does not allow are ignored.

**Record the result** in `.kiro/specs/phase-10t-web-members/tasks.md`, task 5.2 (5.1 to 5.10) and in `.kiro/specs/phase-10t-admin-lists/tasks.md` (5.10 and 5.11).

---

## Part 6: Roles and Policies (GU-97)

The roles and policies pages replace the API guide's 15.1 steps 1 and 2. Start as Alice, TenantAdmin of My Test Org. 6.4 and 6.6 also need Carol, a member (Part 5.4).

**Prerequisites**
- **Setup:** S0, and S1 as Alice with `My Test Org`. For 6.4, 6.6 and 6.8: S2 as Carol (S2 creates the Member role, so 6.1 step 2 then shows the 409 it describes; that is expected).
- **Starting mid-part:** 6.2 and later need the Member role (6.1 step 2 or S2). 6.4 to 6.8 need the Member basics policy attached to Member (6.2). 6.8 step 8 needs an open invitation (gear › **Invitations** › **Invite** any new email).

### 6.1 Roles and the default role (Alice)
1. Open **Roles**. **Expected:** TenantAdmin with **built-in**, type **Built-in**, policies **All**, **Active** 1 (Alice) and **Pending** 0, no **Delete**. The box above the table says "No default role. New members who join by signing in get no role." (unless one was set earlier).
2. **New role**: name `Member`, description `Regular member`, type Application. **Expected:** the Member role's page opens with no policies, "None." under Effective permissions and "Nobody holds this role." under Members. If Member exists already, the dialog shows **409 ROLE_NAME_TAKEN** (try `member` too: names ignore case).
3. **‹ Roles**, then **Set** (or **Change**) in the default role box and pick Member. **Expected:** "Default role: Member…", and Member has the **default** chip. The box is offered at an organization only: when you open a project's **Roles** page in Part 7, it is not there (a project is never joined by signing in, so a default role would never be granted).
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
2. Pick **Module** `settings` and **Add all N matching**, then **Discard**. **Expected:** every settings permission is marked **new**, then gone again.

### 6.4 Members of a role (Alice and Carol)
1. **Roles** › **Member**. **Expected:** Carol is listed if she joined through an invitation with Member (Part 5); otherwise "Nobody holds this role."
2. **Add member**, type `car`. **Expected:** after a moment Carol is offered (a member who already holds the role shows "has the role" and cannot be picked); **Add**. **Expected:** Carol is listed, and the roles list shows Active 1 for Member.
3. **Remove from role** on Carol and confirm. **Expected:** she leaves the table at once and Active goes back to 0. **Members** still lists her (she stays a member). Add her back for 6.6.
4. The **Status** column's filter (**Filter Status**), **Pending**: open invitations to Member show here (and in the roles list's **Pending** column).

### 6.5 Refusals (Alice)
1. **Roles**: **Delete** on Member. **Expected:** **409 ROLE_IN_USE** with the reasons (it is the default role; members hold it). Clear the default role first to see that reason go.
2. **Policies**: **Delete** on Member basics. **Expected:** **409 POLICY_IN_USE** naming Member.
3. **New role** named `TenantAdmin`. **Expected:** **409 ROLE_NAME_TAKEN**.
4. A throwaway role: **New role** `Temp`, then **Delete** it from its page. **Expected:** the roles list opens and Temp is gone at once.
5. **Roles** › **TenantAdmin** › **Remove from role** on Alice. **Expected:** **409 LAST_ADMIN** (the last TenantAdmin cannot lose the role).

### 6.6 A permission change applies without signing in again (Alice and Carol)
Alice and Carol take turns: sign out and sign in as the other each time the step changes person (by hand, two browsers also work). Carol holds Member (6.4).
1. As Carol, open **Members**. **Expected:** the list (Member basics grants `auth.members.read`).
2. As Alice, **Policies** › **Member basics**: **Remove** the members read permission, **Save**.
3. As Carol, reload **Members** (no sign-in). **Expected:** "Permission needed. You need the permission auth.members.read to see this page." (the session reloaded her permissions), and the developer tools' **Requests** shows no call to `/api/members`.
4. As Alice, add it again and **Save**. As Carol, reload **Members**. **Expected:** the list again.
5. As Carol, open **Roles**. **Expected:** "You need the permission auth.roles.read…" (Member basics does not grant it).

### 6.7 Sorting and search on the lists
1. **Roles**: click **Policies**, **Active** and **Pending** twice (most first), **Type**, **Name**. **Expected:** the order changes and the address bar has `sort=…`. Search `regular`: only Member (its description).
2. **Policies**: sort by **Allowed**, **Denied** and **Roles**; search `basics`.
3. On a role's page, **‹ Roles** returns to the same sort and search; on a policy's page, **‹ Policies** does the same.

### 6.8 Denying a permission, and seeing why (Alice and Carol, GU-103)
Alice and Carol take turns as in 6.6; Carol holds Member, and Member basics allows `auth.members.read`.
1. As Alice, **Policies** › **New policy** `No member list`. On its page add **Read Members**, then click **Deny** on its row. **Expected:** the row shows a red **Deny** chip; the bar says "0 allowed · 1 denied · unsaved changes: +1, −0". **Save**. **Expected:** the Policies list shows Allowed 0, Denied 1.
2. **Roles** › **Member** › **Attach policy**: pick No member list. **Expected:** the dialog shows "Denies: auth.members.read" in red. **Attach**. **Expected:** the policy row says "0 allowed · 1 denied"; Effective permissions shows the members read permission as **Denied**, granted by Member basics and denied by No member list.
3. As Carol, reload **Members**. **Expected:** "Permission needed. You need the permission auth.members.read…": the Deny wins over Member basics' Allow.
4. As Alice, **Members** › **Permissions** on Carol's row. **Expected:** her name, email and an **Active** chip; a table of every permission. The **Effect** column's filter (**Filter Effect**) **Denied**: one row, **Read Members**, red **Denied**, "Denied by policy No member list (role Member, My Test Org)". **Clear filters**: **Allowed** rows say "Allowed by policy Member basics (…)", and the rest **Not granted** with "No policy allows it". Sort by **Effect**, search `members`, pick a **Module**: the address bar keeps `permissions=…`, and **‹ Members** returns to the members list's view.
5. Open **Permissions** on Alice's own row. **Expected:** everything **Allowed**, "TenantAdmin of My Test Org".
6. **Effect changes.** On No member list, switch the row back to **Allow**. **Expected:** a **changed** chip and "1 effect change"; **Discard** removes it.
7. **Clean up:** **Roles** › **Member**: **Detach** No member list. As Carol, reload **Members**: the list again. Delete the policy from **Policies**.
8. A pending member (an open invitation, Part 5.6): their **Permissions** page shows "Roles have no effect until the invitation is accepted." and everything **Not granted**.

**Record the result** in `.kiro/specs/phase-10t-policy-deny/tasks.md`, task 7 (6.1 to 6.7 were recorded under GU-97d).

---

## Part 7: Scoped Access (GU-105)

Organizations, child organizations and projects, roles defined at one scope and given at another, and the System members. **Scripted:** `e2e/scoped-access.spec.ts` runs every step below in a browser (`npm run e2e`, see [e2e/README.md](e2e/README.md)); do them by hand to look at the pages. The script uses new people each run; by hand, use Alice and Bob from Part 3 and Part 5 (Bob a member of Alice's organization) and Sam.

**Prerequisites**
- **Setup:** S0; S1 as Alice with `My Test Org`; S2 as Bob (that is 7.3). Sam exists after S0.
- **Starting mid-part:** 7.5 to 7.8 need the project `Case A` (7.4, or S3 with key `CA`) and the role `Case Reviewer` (7.2 step 3). 7.7 and 7.8 need Bob in Case A (7.6, or S4 with Case Reviewer). 7.10 needs Case A. 7.9 and 7.11 stand alone.

Words: a **scope** is System, an organization (a tenant), a child organization, or a project. The top bar shows where the tab is (`My Test Org › Case A`); the address says the same (Words used, **Addresses**).

### 7.1 Where you are (Alice)
1. Sign in as Alice and open http://localhost:5173/. **Expected:** `/my-test-org/for-you`, and the switcher shows `My Test Org`.
2. Open the gear. **Expected:** **Organization: My Test Org** › **Organization settings**, and no **System** section (she is not a System Admin). Close it.

### 7.2 Roles: Defined in and For (Alice)
1. Gear › **Roles**. **Expected:** the address `/my-test-org/admin/roles`, "Roles at My Test Org"; no Type column; **Tenant Admin** with **Built-in**, Defined in **System**, For **People here**. The ⓘ next to **Defined in** and **For** explains each.
2. **New role** `Member`, "Who is this role for?" **People in My Test Org**, **Create**. **Expected:** its page says "Defined in here · For: people here". (Skip if Member exists.)
3. **New role** `Case Reviewer`, **People in each project under My Test Org**. **Expected:** "For: each project"; in **Roles**, For **Each project**.

### 7.3 Bob joins (Alice and Bob)
Part 5 covers invitations; Bob needs to be a member of My Test Org with any role (the script invites him with Member).

### 7.4 A project (Alice)
1. Sidebar › **View all projects**. **Expected:** "Projects in My Test Org" with **Create project**.
2. **Create project**, **Project name** `Case A`. **Expected:** the dialog shows **Access: Private**; **Key** fills in with a suggestion (for example `CA`); you may change it before creating: 2 to 10 capitals and digits, starting with a letter, unique in the organization. It can be changed later; the old key keeps working in addresses. **Create**.
3. **Expected:** the project's **Issues** page at `/my-test-org/projects/CA/issues`, the switcher `My Test Org` and the project header `Case A`, and the project's header above the page: **Projects › Case A**, its name and key, **Project actions** and the **Issues** tab.
4. **Project settings** › **Members**. **Expected:** "Members of Case A", the notice "Project does not inherit roles: roles held in My Test Org do not count here…", and Alice with **Project Admin · Provisioning** (the creator becomes its Admin).
5. Back on **View all projects**, create another project named `case a` (any case). **Expected:** the **Project name** field says another project of the organization is named case a (409 `PROJECT_NAME_TAKEN`). Change the name, type the key `CA`. **Expected:** the **Key** field says another project has the key CA (409 `KEY_TAKEN`). **Cancel**.

### 7.5 Roles at the project (Alice)
**Project settings** › **Roles**. **Expected:** Case Reviewer, Defined in **My Test Org**, its **Delete** disabled (hover: "Defined in My Test Org. Change it there."); Member is not listed (it is given in the organization, not in projects); the built-in Project Admin.

### 7.6 Add members in bulk (Alice)
**Project settings** › **Members** › **Add members**. **Expected:** the people of the scopes above who are not here yet, Bob among them with "My Test Org" beside him. Tick Bob, "Give them a role" **Case Reviewer**, **Add 1 person**. **Expected:** the dialog closes; Bob's row shows Case Reviewer. (When some people cannot be added, the dialog stays open and lists them with the reason.)

### 7.7 The details panel (Alice)
Click Bob's row. **Expected:** a panel on the right: status, **Roles here** with Case Reviewer, **+ Add role**, **View effective permissions**, **Remove from Case A**. Remove the Case Reviewer chip (**Expected:** "No roles in Case A."), then **+ Add role** › Case Reviewer (**Expected:** the chip again). **✕** closes the panel.

### 7.8 Bob in the project (Bob)
1. As Bob, open http://localhost:5173/. **Expected:** the sidebar lists `Case A` under **Projects**.
2. Click `Case A`, then **Project actions**. **Expected:** only **Delete project…** (disabled): no **Project settings**, since he may not change the project. Its pages, opened by their address, say which permission they need.
3. Change the address from `…/issues` to `…/admin/members`. **Expected:** "Permission needed" and why: "Project does not inherit roles: roles you hold in My Test Org do not count in Case A…" (Case Reviewer grants nothing yet).

### 7.9 A child organization (Alice)
1. ⏸ **Ask the person** to add one (no page creates them yet) and tell you the slug it prints. From the repo root:
   ```powershell
   .\scripts\dev-add-child-org.ps1 -Parent 'My Test Org' -Name 'My Test Org West'
   ```
   It prints the child's slug with a random suffix (`my-test-org-west-2cf0c6`) on a line `Slug: …`. If PowerShell shows only a psql NOTICE as an error, the child was still added: read the slug from Sam's gear › **System administration** › **Organizations**.
2. As Alice, open `/{the child's slug}/for-you`. **Expected:** the switcher `My Test Org West`. A child organization has its own address; Alice is not a member, so she opens it by its address.
3. Gear › **Roles**: Member, Defined in **My Test Org** (a child organization inherits roles, so Alice, Tenant Admin above, may manage it). Gear › **Members**: the page opens (nobody is a member yet). Organization settings also has **Access** here, under **People** (Part 10).

### 7.10 Search (Alice)
In My Test Org, type `Case` in the sidebar's **Find a project**. **Expected:** after a moment only `Case A`; clicking it opens its Issues page. Its key (`CA`) finds it too.

### 7.11 System members (Sam)
1. Sign in as Sam and open http://localhost:5173/. **Expected:** `/system/admin/members`, the switcher `System`, and the gear's **System administration**.
2. **System members** lists Sam with **System Admin**. **Remove** on Sam and confirm. **Expected:** **409 LAST_SUPERADMIN** (the last System Admin stays).
3. Add `robertsbeck1979+bob@gmail.com` (Bob) by email. **Expected:** Bob listed with no System roles; **+ Role** offers the System roles (from the System scope). **Remove** Bob. **Expected:** gone; his organization memberships stay.

## Part 8: Each Tab in Its Own Scope (GU-112)

Every page that works in a scope has the scope in its address (Words used, **Addresses**). Each browser tab works in the scope of its address, with one sign-in, so two tabs can show two projects, or two organizations, side by side. **Scripted:** `e2e/scope-per-tab.spec.ts` runs every step below in a browser. By hand, start from the end of Part 7: Alice, Tenant Admin of My Test Org with `Case A`; Bob, a member of My Test Org and of Case A; Sam.

**Prerequisites**
- **Setup:** S0; S1 as Alice with `My Test Org`; S2 as Bob; S3 `Case A` (key `CA`); S4 Bob in Case A (any role).
- **Starting mid-part:** 8.2 to 8.4 need `Case B` (8.1, or S3 with key `CB`). 8.5 stands alone (Bob creates his organization in step 1).

**You end:** Sam, at System.

### 8.1 A second project (Alice)
1. As Alice, sidebar › **View all**, **New project** `Case B`, **Create**. **Expected:** the switcher `My Test Org` and the project header `Case B` and the address `/my-test-org/projects/CB/issues` (or the key you chose).
2. **Project settings** › **Members**. **Expected:** "Members of Case B" with Alice only.

### 8.2 Two tabs, two projects (Alice)
1. In the sidebar, Ctrl-click `Case A` (or middle-click). **Expected:** a new tab opens on Case A; this tab stays on Case B.
2. In the Case A tab, **Project settings** › **Members**: Bob is listed. In the Case B tab: he is not. Reload both. **Expected:** each tab still shows its own project.
3. In the Case B tab, **Add members** › Bob, **Add 1 person**. **Expected:** Bob in Case B. The Case A tab is unchanged; reload it: still Case A.
4. Open the developer tools' **Requests** in either tab. **Expected:** the calls carry `X-GroundUp-Scope` with that tab's scope (not `/auth/me/tenants` and the other `/auth/*` calls, which work on the sign-in itself).

### 8.3 Make this my default (Alice)
1. In the Case B tab, account menu › **Profile and sessions**. **Expected:** "This tab's scope" `My Test Org › Case B`, "Default scope" `My Test Org`, and **Make this my default**.
2. Click it. **Expected:** the default reads `My Test Org › Case B` and the button goes away.
3. Open http://localhost:5173/ in a new tab. **Expected:** it opens Case B's Issues. The Case A tab stays in Case A.

### 8.4 A link to a project you cannot open (Bob)
1. Remove Bob from Case B first (Alice: **Project settings** › **Members** › Bob › **Remove from Case B**), and copy the address of one of Case B's pages.
2. As Bob, open the address. **Expected:** "This page does not exist, or you cannot open it" (whether the project does not exist or he may not open it, the API answers the same) and **Go to For you**, which takes him to My Test Org.
3. Change the key in the address to `NOSUCH`. **Expected:** the same answer.

### 8.5 Two organizations in two tabs (Sam)
1. As Bob, switcher › **Create an organization**: `Bob's Org`, **Create organization**.
2. As Sam, gear › **Organizations**, or open the addresses directly: `/my-test-org/admin/members` in one tab and `/bob-s-org/admin/members` in another. **Expected:** "Members of My Test Org" (Alice, Bob) and "Members of Bob's Org" (Bob), each in its tab; reloading keeps each. A System Admin opens any organization by its address.
3. An enterprise organization (its own sign-in) cannot be opened from another organization's session: its tab says to sign in again (`401 REAUTH_REQUIRED`).

---
## Part 9: Settings (GU-91)

**Settings** lists every setting with the value that applies in the tab's scope and where it comes from. A setting's page shows its value at the scopes above (read-only, each with a link to open it), at the tab's scope (changeable here), and at the scopes below, one list per level. A value set at a scope applies to every scope below that has none; **Clear** removes it, so the scope inherits again. The `demo.*` settings (group Demo) exist to try every kind of editor. **Scripted:** `e2e/settings.spec.ts` runs every step below in a browser. By hand, start from the end of Part 8: Alice, Tenant Admin of My Test Org with `Case A` and `Case B`; Bob, a member; Sam. The API guide's Part 11 changes System settings through Swagger; 9.5 does the same here.

**Prerequisites**
- **Setup:** S0; S1 as Alice with `My Test Org`; S3 twice, `Case A` and `Case B`. For 9.4: S2 as Bob. Sam exists after S0.
- **Also:** the `demo.*` settings come with the dev data; `demo.count` and `demo.text` must have no value yet (or **Clear** them first).
- **Starting mid-part:** 9.2 to 9.4 need My Test Org's Count at 25 (9.1 step 3). 9.5 and 9.6 stand alone.

**You end:** Sam, at System; `demo.text` has no System value, and the setting and group of 9.6 are deleted.

### 9.1 A value at the organization (Alice)
1. As Alice, in My Test Org, gear › **Settings**. **Expected:** `/my-test-org/admin/settings`, "Settings at My Test Org", each setting with **Value here** and **From** (Default for the `demo.*` settings).
2. Search `demo.count`, click **Count**. **Expected:** the address `/my-test-org/admin/settings/demo.count`; "Count", "demo.count · Whole number, 0 to 100 · Default 1"; under **Here: My Test Org** an empty Count field with "Inherits 1 from the default"; under **Below My Test Org**, the lists of child organizations and projects with their counts, Case A and Case B inheriting 1.
3. Enter `25`, **Save**. **Expected:** **Clear** appears next to Save; Case A and Case B read "Inherits 25 from My Test Org".
4. Enter `500`, **Save**. **Expected:** "Could not save Count", HTTP 400 `VALIDATION_FAILED` with the server's message; the value stays 25.

### 9.2 An override in a project (Alice)
1. On the same page, Case A's row, **Set**: enter `40`, **Save**. **Expected:** Case A reads "40 set here" with **Change** and **Clear**; Case B still inherits 25.
2. Turn on **Only show overrides**. **Expected:** only Case A among the projects; the address has `?overrides=true`, and a reload keeps it.

### 9.3 Two tabs, two scopes (Alice)
1. In a second tab, open Case A (sidebar, Ctrl-click Case A), **Project settings** › **Settings** › **Count**. **Expected:** **Here: Case A** shows 40; **Above Case A** shows My Test Org with 25 and **Open My Test Org**, and System inheriting from the default. Nothing above can be changed from here.
2. Reload the first tab. **Expected:** it still shows My Test Org with 25.
3. In the Case A tab, **Clear**. **Expected:** "Inherits 25 from My Test Org". Enter `40` and **Save** again for the next step.

### 9.4 Reading below without changing (Alice and Bob)
1. As Alice, gear › **Policies** › **New policy** `Settings reader` with `settings.read` and `settings.below.read`, **Save**. Gear › **Roles** › **New role** `Settings viewer` for the people in My Test Org, **Attach policy** › Settings reader. Invite Bob with Settings viewer (or give him the role on **Members**).
2. As Bob, gear › **Settings** › **Count**. **Expected:** My Test Org reads "25 set here" and "you cannot change it here", with no field; Case A reads "40 set here", Case B "Inherits 25 from My Test Org", none with **Set** or **Change**.
3. Without `settings.below.read`, the rows below show only "Set (you cannot read it)" or "Not set": a value is not shown to someone who may not read it.
4. **Setting and clearing are separate rights (GU-118).** As Alice, add `settings.below.update` to the Settings reader policy and **Save**. As Bob, reload Count at My Test Org. **Expected:** Case A and Case B show **Set** or **Change**, and no **Clear**. Add `settings.below.delete` too. **Expected:** **Clear** appears on Case A (it has a value). Neither key lets Bob read more than before: `update` and `delete` do not imply `read`.

### 9.5 A value at System (Sam)
1. As Sam, gear › **System administration** › **Settings** › **Text** (`/system/admin/settings/demo.text`). Enter `Hello from System`, **Save**. **Expected:** **Clear** appears; every tenant below inherits it.
2. As Alice, in My Test Org, gear › **Settings** › **Text**. **Expected:** "Inherits Hello from System from System".
3. As Sam, enter `Hello 2`, **Save**. **Expected:** 400 "Letters and spaces only." (the setting's pattern, checked by the server). **Clear**. **Expected:** "Inherits hello from the default".
4. **Secret** (`demo.api-key`): the stored value is never sent to the browser; the field is "New API key" and starts empty. **Locked** (`demo.locked`) is read-only: no field anywhere.

### 9.6 Setting definitions (Sam and Alice)
1. As Sam, gear › **System administration** › **Setting definitions** (`/system/admin/settings-definitions`). **Expected:** tabs **Definitions** (every setting, hidden ones too, with type, group, levels and flags), **Groups** and **Levels** (System, Tenant, Project; read-only, the application registers them in code).
2. **Groups** › **New group**: key `colors`, name `Colors`, **Create**. **Expected:** the group in the list.
3. **Definitions** › **New setting**: key `demo.favorite`, name `Favorite`, group Colors; **Add option** twice: `red`, `blue`; keep the three levels; **Create**. **Expected:** the setting in the list with group Colors and its three levels. **Create** stays disabled while the key or the name is missing or a field is invalid (an option value twice, a minimum length above the maximum, a bad pattern).
4. **New setting** with the key `demo.favorite` again. **Expected:** "Could not save the setting", HTTP 400 "A setting definition with key 'demo.favorite' already exists"; **Cancel**.
5. As Alice, gear › **Settings**: search `favorite`. **Expected:** Favorite in group Colors, with no value. Her gear has no System administration; opening `/system/admin/settings-definitions` offers **Sign in as a System Admin** (she is not one, so that sign-in would end in `SYSTEM_ADMIN_REQUIRED`).
6. As Sam, **Delete** Favorite (the dialog says its values at every scope go too), then **Groups** › **Delete** Colors (its settings would stay, in no group). **Expected:** both gone.

---
## Part 10: Implicit Access (GU-116)

**Scripted:** `e2e/implicit-access.spec.ts` runs a short version (a private, a read-only and an editable project for an organization member). Do this part by hand to see each rule at work. Start from the end of Part 9: Alice, Tenant Admin of My Test Org; Bob and Carol, members of My Test Org (Part 5). If Bob was removed from Case B in 8.4, that does not matter here.

**Prerequisites**
- **Setup:** S0; S1 as Alice with `My Test Org`; S2 twice, as Bob and as Carol (the second time the Member role exists already). For 10.5: anyone outside My Test Org, for example S1 again (signed out) with another organization.
- **Starting mid-part:** 10.1 and 10.2 build the roles and the three projects every later step uses; run them first. 10.6 to 10.9 build on each other in order.

**You end:** Alice, in My Test Org; Bob is no longer a member of My Test Org.

### 10.0 What this part is about

Until now, there was one way into a project: be added to it. Every member of a project is listed on its **Members** page and has the roles given to them there. This is an **explicit** membership.

Jira has a second way, and Project Tracker uses it for projects. A Jira project has an **access level**:

| Jira access level | Who can open the project | Here |
|---|---|---|
| **Private** | Only the people added to the project, and the site's admins | No access |
| **Limited** | Everyone on the site, as viewers | Members of the organization have a viewer role |
| **Open** | Everyone on the site, as members who can change things | Members of the organization have an editor role |

GroundUp provides this as the **implicit role** of a scope: "every member of the scope above has role R here". It is set on a project's (or a child organization's) **Access** page. Nobody is added to the project for it, and nobody appears on its **Members** page because of it.

Five rules, each shown by a step below:

1. **Members of the scope above get the role.** A member of My Test Org (an Active membership there, or a role that counts there) holds the project's implicit role. Someone outside My Test Org gets nothing (10.5).
2. **Explicit roles add to it, and a Deny still wins.** Someone added to the project with another role has both. If one of their roles denies a permission, they do not have it, whatever the implicit role allows (10.4).
3. **The Members page lists explicit members only** (10.3).
4. **Changes apply on the next page.** Making a project private, or changing its role, takes effect on the next request; nobody signs in again (10.8).
5. **Removing someone from the project does not shut them out** while they are a member of My Test Org and the project has an implicit role. Jira works the same way: you cannot keep one site member out of a Limited project (10.7).

Admins above see every project, private ones included: Alice is Tenant Admin of My Test Org, so she can open and manage all of them.

### 10.1 Roles for the projects (Alice)
1. As Alice, in My Test Org, gear › **Policies** › **New policy** `Project readers` with `settings.read`, **Save**. **New policy** `Project editors` with `settings.read`, `settings.update` and `settings.delete`, **Save**. **New policy** `No settings`: add `settings.read`, then click **Deny** on its row (a red **Deny** chip), **Save**.
2. Gear › **Roles** › **New role** `Viewer`, **People in each project under My Test Org**, **Create**, **Attach policy** › Project readers. The same for `Editor` (Project editors) and `Settings blocked` (No settings).
   **Why:** the Access page offers only roles given in projects. The settings permissions make the difference visible: a Viewer can read a project's settings, an Editor can change them.

### 10.2 Three projects with three kinds of access (Alice)
1. Sidebar › **View all projects** › **Create project** `Alpha`. Then `Beta` and `Gamma` the same way.
2. In **Alpha**, **Project settings** › **Access** (it is in projects and child organizations, not in My Test Org itself). **Expected:** "Access to Alpha", the note "Private: only the people on Alpha's Members page, and the Admins of My Test Org and above, can open Alpha", and the choice **Members of My Test Org: No access (private)**. Leave it.
3. In **Beta**, **Project settings** › **Access** › choose **Viewer**, **Save**. **Expected:** "Every member of My Test Org has the Viewer role in Beta, without being listed on Members."
4. In **Gamma**, **Access** › choose **Editor**, **Save**. **Expected:** the same note with Editor.
5. In **Alpha**, **Members** › **Add members** › Bob, role **Editor**. In **Beta**, **Members** › **Add members** › Carol, role **Settings blocked**.
   **Why:** Alpha is private, so Bob gets in only because he is added. Carol is added to Beta to show that a Deny wins (rule 2).

| Project | Members of My Test Org get | People added |
|---|---|---|
| Alpha | nothing (private) | Bob, Editor |
| Beta | Viewer | Carol, Settings blocked |
| Gamma | Editor | nobody |

### 10.3 What Bob sees (Bob)
1. As Bob, in My Test Org. **Expected:** the sidebar lists Alpha, Beta and Gamma (the first five projects he can open, as he has opened none). **Find a project** `Gamma`: it is found.
2. Open **Alpha** › **Project settings** › **Settings** › **Count**. **Expected:** under **Here: Alpha** a field he can change. **Rule:** his explicit Editor role.
3. Open **Beta** › **Settings** › **Count**. **Expected:** the value with "you cannot change it here", no field. **Rule 1:** he is not a member of Beta, but as a member of My Test Org he has Beta's Viewer role.
4. Open **Gamma** › **Settings** › **Count**. **Expected:** a field he can change. **Rule 1**, with Gamma's Editor role.
5. Open Beta's Members (`…/projects/{Beta's key}/admin/members`; the menu item is disabled). **Expected:** "Permission needed", and "You have the Viewer role in Beta as a member of My Test Org. It does not include auth.members.read. For more, ask for a role in this project." Viewer allows only `settings.read`, so Bob can open Beta but not its member list.
6. As Alice, Beta › **Members**. **Expected:** Carol (and Alice, its creator), not Bob. **Rule 3:** the Members page lists explicit members only. Bob is not listed, although he can open Beta through the implicit Viewer role.

### 10.4 What Carol sees (Carol)
1. As Carol, in My Test Org. **Expected:** the sidebar lists Beta and Gamma, not Alpha (Alpha does not show in **View all projects** either). **Find a project** `Alpha`: nothing. **Why:** Alpha is private and she was not added to it.
2. Open **Beta** › **Project settings** › **Settings**. **Expected:** she cannot read them ("Permission needed"). **Rule 2:** as a member of My Test Org she has Viewer, which allows `settings.read`, but her Settings blocked role denies it, and a Deny wins.
3. Open **Gamma** › **Settings** › **Count**. **Expected:** a field she can change.

### 10.5 Someone outside the organization
Sign in as anyone who is not a member of My Test Org (for example a person who signed up with their own organization in Part 3) and open Gamma's address. **Expected:** "This page does not exist, or you cannot open it". **Rule 1:** the implicit role reaches only the members of the scope above.

### 10.6 Why someone has a permission (Alice)
1. In **Gamma**, **Members** › **Add members** › Carol, role **Editor**. **Expected:** Carol is now listed in Gamma.
2. Click Carol › **View effective permissions**, search `settings.read`. **Expected:** two sources: "Allowed by policy Project editors (role Editor, Gamma)" from her explicit role, and "Allowed by policy Project editors (role Editor as a member of My Test Org, Gamma)" from the implicit one.
   **Why:** the explanation says where each grant comes from, so you can see why someone can open a project they were never added to.

### 10.7 Removing someone who still has access (Alice)
In **Gamma**, **Members** › Carol › **Remove from Gamma**, confirm. **Expected:** Carol leaves the list, and the page says "{Carol's name} is no longer a member of Gamma, but can still open it as a member of My Test Org (see Access)." As Carol, Gamma › **Settings** › **Count** still has a field. **Rule 5.**

### 10.8 Making Beta private (Alice, then Bob and Carol)
1. As Alice, Beta › **Access** › **No access (private)**, **Save**. **Expected:** the note says Private.
2. As Bob, reload. **Expected:** Beta is gone from the sidebar; opening its address shows "This page does not exist, or you cannot open it". **Rule 4:** no sign-in needed; his next request is refused.
3. As Carol, reload. **Expected:** Beta is still in her sidebar: she was added to it. Her Settings blocked role still applies there.

### 10.9 Removing Bob from the organization (Alice)
1. As Alice, gear › **Members** › Bob › **Remove from My Test Org**, confirm.
2. As Bob, reload. **Expected:** Gamma is gone (he was there only as a member of My Test Org), and so is Alpha (his membership there hung under his membership of My Test Org and ended with it).

### What each person could do (10.2 to 10.5)

| | Alpha (private) | Beta (members are Viewers) | Gamma (members are Editors) |
|---|---|---|---|
| **Alice** (Tenant Admin) | opens, changes | opens, changes | opens, changes |
| **Bob** (member; Editor in Alpha) | changes (his own role) | reads, cannot change | changes |
| **Carol** (member; Settings blocked in Beta) | cannot see it | opens, cannot read settings (the Deny wins) | changes |
| **Someone outside My Test Org** | nothing | nothing | nothing |

---
## Part 11: Addresses and the Shell (GU-117)

Every page has an address you can copy, bookmark or open in a new tab, as in Jira: `/my-test-org/projects/WS/issues`. An organization can also be served on its own host, `my-test-org.localhost:5173`, where its addresses leave out the slug. **Scripted:** `e2e/addresses.spec.ts` runs every step below (with its own organization `E2E Host` on `e2e-host.localhost:5173`). By hand, start from the end of Part 10: Alice, Tenant Admin of My Test Org; Carol, a member; Sam.

**Prerequisites**
- **Setup:** S0; S1 as Alice with `My Test Org` (the dev realm accepts sign-ins on `my-test-org.localhost:5173`, so the name matters for 11.5); S2 as Carol; S3 twice, `Gamma` (key `GA`) and `Alpha` (Private, Carol not added). Sam exists after S0.
- **Also:** 11.5 step 4 needs a child organization (7.9's script); step 5 needs `Second Org` (S5). Skip those steps without them.
- **Starting mid-part:** each step stands alone given the setup; 11.4 ends with Carol removed from Alpha again.

`*.localhost` needs no hosts file: browsers send it to your machine. The dev realm accepts sign-ins from `my-test-org`, `second-org` and `e2e-host` `.localhost:5173` only (Keycloak takes no wildcard in a host), so use My Test Org here.

**You end:** Alice, in My Test Org.

### 11.1 A link opens the same page in a new tab (Alice)
1. As Alice, open **Gamma**, **Project settings** › **Roles**. **Expected:** the address `/my-test-org/projects/{key}/admin/roles`.
2. Copy the address into a new tab. **Expected:** "Roles at Gamma", the switcher `My Test Org` and **Project settings** › `Gamma` in the menu, without going through any menu.
3. Ctrl-click a project in the sidebar, and a page in Organization settings' menu. **Expected:** each opens in a new tab on its page.

### 11.2 A key in any case (Alice)
In the address, write Gamma's key in lower case (`…/projects/ga/admin/members`). **Expected:** the address changes to the stored key (`…/projects/GA/admin/members`) and the page opens. Keys are matched without case and shown in capitals.

### 11.3 A private project's address (Carol)
1. As Carol, open the address of **Alpha** (private; she was not added). **Expected:** "This page does not exist, or you cannot open it".
2. Change the key to `NOSUCH`. **Expected:** the same answer. The API answers both with the same 404, so an address does not tell an outsider whether a project exists.

### 11.4 Losing access while the address is cached (Alice and Carol)
1. As Alice, add Carol to **Alpha** (**Members** › **Add members**). As Carol, open Alpha's **Settings**. **Expected:** the switcher `My Test Org` and `Alpha` in the Project settings menu.
2. As Alice, remove Carol from Alpha.
3. As Carol, open another of Alpha's pages, or reload. **Expected:** "This page does not exist, or you cannot open it". The app keeps an address's answer for the whole session (keys never change), but loading the page in the project, and every API call there, are checked again and refused.

### 11.5 An organization on its own host (Alice)
1. Open http://my-test-org.localhost:5173/projects/{Gamma's key}/issues. **Expected:** "Sign in to open this page".
   **Why:** the dev default domain is `localhost`, a single label, and browsers do not share a cookie between `localhost` and `my-test-org.localhost`. So each host keeps its own sign-in cookie. With a domain such as `example.com` the cookie is shared by every `{slug}.example.com`.
2. Click **Sign in**. **Expected:** no Keycloak form (Keycloak still has your session from `localhost`), and you are back on Gamma's Issues on `my-test-org.localhost:5173`, the switcher `My Test Org` and the project header `Gamma`.
3. Hover the sidebar's links. **Expected:** `/for-you`, `/projects/{key}/issues`: no slug. Open `/admin/roles` in a new tab on this host. **Expected:** "Roles at My Test Org".
4. A child organization on its parent's host: open http://my-test-org.localhost:5173/{the child's slug}/for-you (Part 7.9). **Expected:** the switcher `My Test Org West`.
5. Another organization on this host: open http://my-test-org.localhost:5173/second-org/for-you (Alice's Second Org, Part 3.3). **Expected:** "This page does not exist, or you cannot open it". On an organization's host, only that organization and the organizations under it open.

### 11.6 A System Admin on an organization's host (Sam)
1. Account menu › **Sign out**, then open http://my-test-org.localhost:5173/system/admin/members. **Expected:** **Sign in as a System Admin**.
2. Click it and sign in as Sam. **Expected:** back on `my-test-org.localhost:5173/system/admin/members`, "System members", the switcher `System`. The System sign-in goes through the shared realm whatever the host, and its session has no organization.
3. As Alice (not a System Admin), the same button signs her in at Keycloak and then refuses: the sign-in did not complete, `SYSTEM_ADMIN_REQUIRED`.

**Record the result** in `.kiro/specs/phase-10p-addresses-shell/tasks.md`, task 9.

---
## Part 12: Permission Keys and the Policy Editor (GU-118, GU-110)

Every permission key reads `module.resource.operation` (`auth.roles.update`), or `module.operation` for a module with one resource (`settings.read`). Each key has an **access level**: **Read**, **Write** or **Permissions management** (granting access). Nothing is implied: `update` does not allow `read`. A key can **ask for** others (`auth.roles.update` asks for `auth.roles.read`); the policy editor warns about the ones missing and never blocks a save. **Scripted:** `e2e/permission-keys.spec.ts` runs steps 12.1 to 12.3 (12.1 step 3 and 12.3 step 3 by hand only). By hand, sign in as Alice, Tenant Admin of My Test Org, on **Policies**.

**Prerequisites**
- **Setup:** S0, and S1 (any founder; the steps do not name the organization).
- **Starting mid-part:** 12.2 and 12.3 work in any policy (12.3 step 2 counts on `Role editors` from 12.1 holding Update Roles; in a new policy all three are added).

### 12.1 A permission that asks for another (Alice)
1. **New policy** `Role editors`, **Create and choose permissions**. Search `auth.roles.update`, **Add ›**, **Save**. **Expected:** a warning above the table, "Some permissions here are not much use without: Read Roles", and the row on the right says "Needs: Read Roles" with **Add these**. The policy saved all the same.
2. Click **Add these (1)** in the warning. **Expected:** the warning goes, `auth.roles.read` is on the right as **new**, the bar says "unsaved changes: +1" and "Read 1 · Write 1 · Permissions management 0". **Save**. **Expected:** "2 allowed · 0 denied".
3. Set `auth.roles.read` to **Deny**. **Expected:** the warning is back: a denied permission does not count as present. Set it back to **Allow**.

### 12.2 A whole module by access level (Alice)
1. Pick **Module** `auth`. **Expected:** three buttons, **Read only**, **Read and write**, **Full access**, and the **Resource** filter lists the resources of `auth`.
2. **Read only**. **Expected:** "Read 7 · Write 1 · Permissions management 0" (every Read key of `auth`; the one Write key stays).
3. **Read and write**, then **Full access**. **Expected:** Write 11, then Permissions management 8. Nothing is saved: **Discard** returns to "2 allowed · 0 denied".

### 12.3 Add all N matching (Alice)
1. Clear the search. Pick **Resource** `roles` and **Access level** `Write`. **Expected:** the table lists Create, Update and Delete Roles, and the button says **Add all 3 matching ›**.
2. Click it. **Expected:** two are added as **new** (Update is in the policy already), "Write 3". **Discard**.
3. With no filter, 30 permissions match. **Expected:** the button is enabled up to 500 matches; above that it is disabled with "Narrow the filters".

**Record the result** in `.kiro/specs/phase-10q-permission-keys/tasks.md`, task 6.

---
## Part 13: Projects (GU-113)

A project is the container of a team's work inside an organization, with its own people, roles and settings, as in Jira. Its **key** (`WEB`) is in its addresses. Creating a project needs the permission `projects.projects.create` in the organization. A project's **access level** says who in the organization can open it: **Private** (only people with a role in it), **Limited** (every member of the organization is a Project Viewer: may read it), **Open** (every member is a Project Member). **Scripted:** `e2e/projects.spec.ts` runs steps 13.1 to 13.4. By hand, use a new person, Dana, who founds an organization with no projects, and Erin, whom Dana invites as a plain member. Steps 13.5 to 13.7 use the project's **Details** page: **Project settings** › **Details**.

**Prerequisites**
- **Setup:** S0 only: 13.1 is Dana's S1 with `Tracker Org` (the organization must have no projects yet), and 13.3 invites Erin (any new email; the invitation is part of the test).
- **Starting mid-part:** 13.2 needs `Web Store` (13.1). 13.4 needs Erin a plain member (13.3, or S2). 13.5 to 13.7 work on `Limited Shop` (13.4, or S3 with **Access** Limited) and build on each other in order.

### 13.1 The first project (Dana)
1. Dana signs up with a new organization `Tracker Org` and opens **For you**. **Expected:** "Create your first project" with a button of the same name.
2. Click it. **Expected:** the dialog **Create project** with **Project name**, **Key**, **Description (optional)** and **Access**, **Private** unless you choose another, with a line saying what the level gives. Type the name `Web Store`. **Expected:** **Key** fills in with a suggestion (`WS`).
3. **Create**. **Expected:** the project's **Issues** page at `/tracker-org/projects/WS/issues`, the switcher `Tracker Org` and the project header `Web Store`. Back on **For you**, the first-project card is gone.

### 13.2 More projects, the list, and refusals (Dana)
1. In the sidebar, **Create project**, name `Mobile App`. **Expected:** you land in it, and the sidebar's **Projects** shows `Mobile App` then `Web Store`: the projects you opened last, newest first (at most five).
2. Sidebar › **View all projects**. **Expected:** "Projects in Tracker Org" listing both with their key and **Private**. **Find a project** `mob` in the sidebar finds `Mobile App` (the key `MA` finds it too).
3. **Create project**, name `web store` (any case). **Expected:** under **Project name**: "Another project of this organization is named web store." (HTTP 409 `PROJECT_NAME_TAKEN`). Change the name. **Expected:** the error under **Project name** goes at once. Type the key `WS`. **Expected:** under **Key**: "Another project of this organization has the key WS." (409 `KEY_TAKEN`). **Cancel**.

### 13.3 A member without the permission (Erin)
1. As Dana, **Roles** › **New role** `Member` (for people in the organization), then **Invitations** › invite Erin with it, and Erin accepts.
2. As Erin, **For you**. **Expected:** "No projects yet" and no button to create one (Dana's projects are private and Erin has no role in them).
3. **Expected:** the sidebar's **Create project** is disabled (hover: "Needs the permission projects.projects.create"), and so is **Create project** on the Projects page. **Why:** the key is only held by a Tenant Admin (or a role that includes it).

### 13.4 Limited and Open (Dana, Erin)
1. As Dana, **Create project** `Limited Shop`, **Access** `Limited`. **Expected:** the line under **Access** says every member of the organization can open the project and read it. **Create**.
2. As Erin, sidebar › **View all projects**. **Expected:** `Limited Shop` is listed with **Limited**; the first project (Private) is not. Open it. **Expected:** its Issues page; the switcher `Tracker Org` and the project header `Limited Shop`.
3. Erin opens the project's **Roles** page (`…/projects/{key}/admin/roles`). **Expected:** "Permission needed", naming `auth.roles.read`: reading the project is all she has. As Dana, **Members** at the project. **Expected:** Erin is not listed (she holds the role without a row).

### 13.5 Details and the key (Dana)
1. As Dana, open `Limited Shop`, **Project settings** › **Details**. **Expected:** "Details of Limited Shop" with the sections **Details**, **Access**, **People** and **Delete project**.
2. Change **Project name** to `Renamed Shop` and **Key** to `RS`. **Expected:** under **Key**: "Links with the old key keep working and open the project with the new one. The old key cannot be used by another project." **Save details**. **Expected:** the address changes to `…/projects/RS/admin/project`, and the Project settings menu shows `Renamed Shop`.
3. Open the old address (`…/projects/{old key}/issues`). **Expected:** it opens the project, and the address becomes `…/projects/RS/issues`.
4. **Create project** with the old key. **Expected:** "Another project of this organization has the key {old key}" (`KEY_TAKEN`): an old key stays taken. In the details form, give a project the key of another project. **Expected:** the same refusal under **Key**.

### 13.6 Who can open it (Dana, Erin)
1. On **Details** › **Access**, choose **Private**, **Save access**. **Expected:** the button greys out (nothing left to save). As Erin, open the project's address. **Expected:** "This page does not exist, or you cannot open it".
2. Choose **Open**, **Save access**. As Erin, reload. **Expected:** the project opens for her, and her sidebar lists it once, under its current name (she first opened it under its old name and key). On its **Details** page she can read the fields, but every field and **Save details**, **Save access** are disabled (hover: "Needs the permission projects.projects.update").
3. In **Access**, a person with `projects.projects.update` but without `auth.roles.assign` sees the choice disabled with the note that changing who can open the project also needs `auth.roles.assign`.

### 13.7 Deleting a project (Dana)
1. **Details** › **Delete project…** (or **Project settings** › **Delete project…**). **Expected:** a dialog asking for the project's key; **Delete project** stays disabled until it matches (any case).
2. Type the key, **Delete project**. **Expected:** you land on **Projects**; `Renamed Shop` is not listed, and Erin gets "does not exist" for its address. **Create project** with the key `RS` (a new name, no reload in between). **Expected:** it works: a deleted project's keys are free. The top bar and the sidebar show the new project's name, never the deleted one's.

**Record the result** in `.kiro/specs/phase-10r-projects/tasks.md`, tasks 6, 7, 8 and 9.

---

## Part 14: Issues (GU-92)

An issue is a piece of work in a project. Its key is the project's key and a number that counts up per project: `WS-1`, `WS-2`. A number is never given again, even after a delete, and when the project's key changes, its issues show the new key while their old addresses keep working. A project's **Issues** page lists them; clicking one opens it in a section to the right of the list, which narrows, as in Jira. Each issue also has a page of its own, `/{slug}/browse/WS-1`. Reading issues needs `projects.issues.read` in the project, creating `create`, changing `update`, deleting `delete`: a **Project Viewer** reads, a **Project Member** also creates and changes, the **Project Admin** also deletes. **Scripted:** `e2e/issues.spec.ts` runs steps 14.1 to 14.10. By hand, use Dana's `Tracker Org` from Part 13 and its project `Web Store` (`WS`, Private); Erin is the plain member Dana invited in 13.3.

**Prerequisites**
- **Setup:** S0; S1 as Dana with `Tracker Org`; S3 `Web Store` with key `WS` and no issues yet. For 14.7: S2 as Erin, with no role in Web Store.
- **Starting mid-part:** the steps build on each other: 14.2 and 14.3 need `WS-1` (14.1); 14.4 to 14.6 need `WS-1` In Progress (14.2) and `WS-2` (14.4); 14.7 and 14.8 use the key `WEB` from 14.6 and the issue `WEB-3`; 14.9 uses `WEB-1` (Bug, In Progress, Dana), `WEB-2` (no assignee) and `WEB-4` from 14.8; 14.10 uses `WEB-1` and Erin from 14.7. Start at 14.1 unless those issues exist.

### 14.1 An issue from the list (Dana)
1. As Dana, open `Web Store`. **Expected:** its **Issues** page: "No issues yet." and a **Create issue** button.
2. **Create issue**. **Expected:** the dialog **Create issue**, with **Project** set to `Web Store (WS)`, **Title**, **Type** (Task), **Priority** (Medium), **Assignee** and **Description (optional)**.
3. Title `Login fails on Safari`, Type **Bug**, Priority **High**. In **Assignee**, type `Da`. **Expected:** Dana is offered: the project's members are (Dana created it, so she is its Project Admin). **Create**.
4. **Expected:** the address `…/projects/WS/issues?selectedIssue=WS-1`. The list shows `WS-1`, Bug, High, Dana, with its row highlighted, and the issue is open in a section to the right; the list stays visible beside it. Under the form: "Created by Dana on {date}".

### 14.2 The section (Dana)
1. Set **Status** to **In Progress**. **Expected:** **Save** and **Cancel** become enabled. **Cancel**. **Expected:** the status is To Do again and both buttons are disabled.
2. **In Progress** again, **Save**. **Expected:** the row shows In Progress, and a line "Updated {date}" appears under "Created by". (Who updated is not shown: that comes with the audit trail, GU-39.)
3. Close the section (**×**). **Expected:** the address loses `?selectedIssue=WS-1` and the list takes the whole width. Press the browser's **Back**. **Expected:** the issue opens again. Copy the address into a new tab. **Expected:** the same list with the same issue open.
4. Optional (an agent that cannot resize the window skips it): make the window narrower than about 900 pixels. **Expected:** the section takes the whole width and the list is hidden; closing it shows the list.

### 14.3 A field error (Dana)
1. In the section, **Story points** `2000` and **Estimate (hours)** `1.25`, **Save**. **Expected:** under **Story points**: "'Story Points' must be between 0 and 1000. You entered 2000."; under **Estimate (hours)**: "At most one decimal place." (HTTP 400 `VALIDATION_FAILED`, with the correlation ID in the panel above **Save**).
2. **Cancel**. **Expected:** both fields are empty again.

### 14.4 From the top bar; search, filter and sort (Dana)
1. Open **For you**, then the top bar's **Create**. **Expected:** the same dialog, with **Project** set to `Web Store`, the project you opened last. Title `Checkout button misaligned`, **Create**. **Expected:** you land on Web Store's list with `WS-2` open beside it.
2. In **Search title or key**, type `WS-1`. **Expected:** only `WS-1` (the key is not stored, so `WS-1` and `1` both mean "number 1"). Type `checkout`. **Expected:** only `WS-2` (other text searches the title). Clear the search. **Expected:** `WS-2` then `WS-1`: newest first.
3. Click the funnel next to the **Status** column's title (**Filter Status**). **Expected:** a small panel with To Do, In Progress and Done. Tick **In Progress**. **Expected:** only `WS-1`, at once. Press **Escape**. **Expected:** the panel closes; above the table a chip "Status: In Progress" and **Clear filters**; the funnel is blue; the address has `status=1`. **Clear filters**. **Expected:** both issues again, no chips. Click the **Key** column's title. **Expected:** `WS-1`, `WS-2` (by number: `WS-10` would come after `WS-9`). Click again. **Expected:** the other way round.

### 14.5 The issue on its own page (Dana)
1. In the section, **Open in full page** (the arrows next to **×**). **Expected:** `/tracker-org/browse/WS-2`, the project's header, Web Store highlighted in the sidebar, and the same form.
2. Type the address with the key in lower case, `/tracker-org/browse/ws-2`. **Expected:** it opens, and the address becomes `…/browse/WS-2`.
3. `/tracker-org/browse/WS-99`. **Expected:** "WS-99 does not exist, or you cannot open it." `/tracker-org/browse/nonsense`. **Expected:** "This page does not exist, or you cannot open it".
4. Back on `WS-2`'s page, **All issues of Web Store**. **Expected:** the project's list.

### 14.6 A new project key (Dana)
1. **Project settings** › **Details**, **Key** `WEB`, **Save details**.
2. Open `/tracker-org/browse/WS-1`. **Expected:** the issue opens and the address becomes `…/browse/WEB-1`.
3. The project's list. **Expected:** `WEB-2` and `WEB-1`. **Create issue**, title `Third`. **Expected:** `WEB-3`: the numbers go on.

### 14.7 A viewer and a member (Dana, Erin)
1. As Dana, **Details** › **Access**: **Limited**, **Save access**. As Erin, open the project's list and `WEB-1`. **Expected:** she sees the issues; **Create issue** is disabled (hover: "Needs the permission projects.issues.create"); the section says "You can read this issue. Needs the permission projects.issues.update to change it." with every field disabled, and **Delete issue…** disabled.
2. As Erin, the top bar's **Create**. **Expected:** under **Project**: "Needs the permission projects.issues.create in this project.", and **Create** disabled. **Cancel**.
3. As Dana, **Access** **Open**, **Save access**. As Erin, reload. **Expected:** the fields are enabled; set **Priority** **Lowest** and **Save**. **Expected:** the row shows Lowest. **Delete issue…** stays disabled (hover: "Needs the permission projects.issues.delete").
4. As Erin, type `Eri` in **Assignee**. **Expected:** Erin is not offered: she opens the project through its access level and is not on its **Members** page. Only people listed there can be assigned.

### 14.8 Deleting an issue (Dana)
1. Open `WEB-3`, **Delete issue…**. **Expected:** "Delete WEB-3?", saying its number is not given to another issue. **Delete**. **Expected:** the section closes and the list shows `WEB-2`, `WEB-1`.
2. `/tracker-org/browse/WEB-3`. **Expected:** "WEB-3 does not exist, or you cannot open it."
3. **Create issue**, title `Fourth`. **Expected:** `WEB-4`, not `WEB-3`.
### 14.9 Column filters, chips and the page size (Dana, GU-92B)
Each column with a funnel filters the list; the address keeps the view, so a copied link opens it. The list shows `WEB-4`, `WEB-2`, `WEB-1` (newest first).
1. Open `WEB-2`; **Due date** `2027-01-15` (the browser's date picker), tick **Flagged**, **Save**. **Expected:** the row shows a flag in the **Flagged** column and the due date in **Due**. Close the section (**×**).
2. **Filter Assignee**: tick **Unassigned**. **Expected:** `WEB-4`, `WEB-2`. Tick **Me** too. **Expected:** all three (Me is Dana, who has `WEB-1`). **Escape**. **Expected:** the chip "Assignee: Unassigned, Me"; the address has `assignee=none,me`. **Clear filters**.
3. **Filter Flagged**: **Flagged**. **Expected:** only `WEB-2`. **Escape**. Copy the address into a new tab. **Expected:** the same: only `WEB-2`, with the chip "Flagged: Flagged". Close that tab. Click the chip's **×**. **Expected:** all three.
4. **Filter Due**: **From** `2027-01-01`, **To (included)** `2027-01-31` (each opens a date picker; you never type the format). **Expected:** only `WEB-2`; the chip "Due: Jan 1 – 31, 2027" (in your locale's words). **Clear filters**.
5. **Filter Title**: type `Four`. **Expected:** only `WEB-4` as you type. **Escape**, **Clear filters**. **Filter Type**: tick **Bug**. **Expected:** only `WEB-1`. **Clear filters**.
6. **Rows per page** (under the table) **50**. **Expected:** the address has `pageSize=50`. Open `…/projects/WEB/issues?pageSize=500`. **Expected:** a note "At most 100 per page." above the table (the API returns at most 100), and **Rows per page** shows 100.
7. Optional (an agent that cannot resize the window skips it): make the window about 390 pixels wide and open `…/projects/WEB/issues?status=1`. **Expected:** the chip "Status: In Progress" and the funnels still show; the table scrolls sideways.

**Record the result** in `.kiro/specs/phase-10s-issues/tasks.md`, task 7.

### 14.10 For you: the issues assigned to you (Dana, Erin, GU-92D)

**For you** lists the issues assigned to you in every project you can open, newest update first; a project you cannot open is left out. It uses `WEB-1` (assigned to Dana) and Erin from 14.7.

1. As Dana, create a second project `Mobile App` (it suggests a key, for example `MA`). On its list, **Create issue**: title `Crash on start`, **Assignee** Dana, **Create**.
2. Open **For you**. **Expected:** a card **Assigned to me** with `MA-1` (Project: Mobile App) above `WEB-1` (Project: Web Store), the most recently updated first. There is a **Project** column and no **Assignee** column.
3. **Filter Project**: type `Mobile`. **Expected:** only `MA-1`; the address has `project=Mobile`. **Escape**, **Clear filters**. **Expected:** both again.
4. Click the `WEB-1` row. **Expected:** the issue's own page, `/tracker-org/browse/WEB-1`.
5. As Erin, open **For you**. **Expected:** "No issues are assigned to you." (she can open Web Store, but nothing is assigned to her, and she cannot open Mobile App).

**Record the result** in `.kiro/specs/phase-10s-my-issues/tasks.md`, task 2.

---
## Part 15: Logs and Traces (GU-123)

The API logs through `ILogger<T>` with Serilog underneath. Each request gives one line, `HTTP GET /api/... responded 200 in 12 ms`, carrying the request's correlation ID (the one an error panel shows), its trace ID and, when signed in, its `UserId`, `TenantId` and `ScopeKey`. In development the API sends its logs, traces and metrics to the Aspire Dashboard (http://localhost:18888, a container started with Postgres) and writes the same lines as JSON to `apps/ProjectTracker/logs/project-tracker-{date}.json` (git-ignored; one file a day, the last three kept). Logs hold IDs, never email addresses, names or tokens, and neither logs nor traces hold query strings. Not scripted: the integration tests cover the content (`ObservabilityApiTests`, `RequestContextTelemetryTests`).

**Prerequisites**
- **Setup:** S0 (the dashboard comes up with the containers: **Check:** http://localhost:18888 opens). S1 as any founder with `Log Org`; S3 `Alpha` with key `AL` and S3 `Beta` with key `BE`.
- **Starting mid-part:** 15.1 and 15.2 stand alone; 15.3 uses the issue `AL-1` from 15.1 only to have a page to open.

**You end:** the founder, in Log Org.

### 15.1 From an error panel to its log lines
1. Open `Alpha`, **Create issue**, title `First`, **Create**. In the section, **Story points** `2000`, **Save**. **Expected:** the field error under **Story points** and an error panel with **HTTP 400**, **VALIDATION_FAILED** and a correlation ID. Copy the ID.
2. In the dashboard, **Structured logs**, select **project-tracker-api** if asked, and filter on `CorrelationId` equals the copied ID (the filter button next to the search box; if the filter does not apply, type the ID in the search box, or open the line from the list). **Expected:** the line `HTTP PUT /api/issues/AL-1 responded 400 in … ms`. Open it. **Expected:** `CorrelationId`, `UserId`, `TenantId` and `ScopeKey` (`project:{Alpha's id}`), no email address.
3. ⏸ **Ask the person** to run this in a terminal, from the repo root, with the copied ID, and to tell you what it prints:
   ```powershell
   Select-String -Path apps/ProjectTracker/logs/*.json -Pattern '{the copied ID}'
   ```
   **Expected:** the same line, as JSON, with `"StatusCode":400` and `"@tr"` (its trace ID).
4. ⏸ **Ask the person** to look at the API's console: it shows the line too, with the ID after the level: `[12:34:56 INF] {ID} HTTP …`.

### 15.2 A sign-in, through Postgres and Keycloak
1. Account menu › **Sign out**, then **Sign in** as the founder.
2. In the dashboard, **Traces**. **Expected:** a trace `project-tracker-api: GET auth/callback` from a moment ago. Open it. **Expected:** under the request span, database spans (Npgsql, `project_tracker`) and `HTTP POST` and `GET` spans to `localhost:8080` (the code exchanged for tokens at Keycloak).
3. Select the Keycloak `POST` span. **Expected:** its `url.full` ends at the path: no `?`, so no code or email in it. Select the request span. **Expected:** no `url.query` attribute.
4. Back in **Structured logs**, the lines of that sign-in have a link to this trace (the **Trace** column).

### 15.3 Two tabs, two scopes
1. Open `Alpha`'s Issues page, then Ctrl-click `Beta` in the sidebar so it opens in a new tab. Reload each tab once.
2. In each tab, open the developer tools' **Requests** and note the `X-GroundUp-Scope` header of the issue list's call (`project:{id}`; the ids differ).
3. In the dashboard's **Structured logs**, search `issues`. **Expected:** the request lines of the two lists, each with the `ScopeKey` of its own tab's header, and the same `UserId`. Two tabs never mix their context.

**Record the result** in `.kiro/specs/phase-10u-observability/tasks.md`, task 6.

---
## Part 16: Enterprise Organizations (GU-69)

An enterprise organization is for a company that manages its own accounts in its own sign-in system (Entra ID, Okta and the like). It gets its own Keycloak realm (`org-{its id}`), so its users, passwords, sessions, signing keys and login rules are separate from every other organization's, and it lives on its own address (`acme-….localhost:5173`). This part is the journey a customer takes with none of our staff involved: Olive, an ordinary person, creates her company's organization from the Session page and sends its first admin the invitation link; Ada, the first admin, accepts on the organization's address and connects the company's sign-in system in the realm's Keycloak console; then the company's staff sign in with their work accounts and work. The company here is `corp-idp`, a pretend sign-in system that exists only in development (`apps/ProjectTracker/keycloak/keycloak.md`). Scripted in `e2e/enterprise.spec.ts` (Part 16 for Sam's way, Part 16B for this story).

**The people** (everyone's password is in the table; `corp-idp`'s accounts are its employees, the same on every machine):

| Who | Signs in where | Username or email | Password |
|---|---|---|---|
| **Olive Owner**, who creates the organization | the shared address (http://localhost:5173) | `robertsbeck1979+owner@gmail.com` | `Owner123!Owner` |
| **Ada Admin**, its first admin: a password account in the organization's realm, and a Corp employee with the same email | the organization's address | `robertsbeck1979+acme-admin@gmail.com` (password account); `acme-admin` (Corp) | `Corp123!Corp` (both) |
| **Ana**, **Ben**, **Leo**, Corp employees | the organization's address, through Corp | `ana`, `ben`, `leo` | `Corp123!Corp` |
| The **Keycloak admin** | http://localhost:8080/admin/master/console | `admin` | `admin` |

**One browser is enough.** The organization's address has its own sign-in cookies, separate from the shared address's, so Olive stays signed in on http://localhost:5173 the whole time. On the organization's address one person is signed in at a time: to switch, sign out there first (it also ends the Corp session, so Corp asks the next person for their password). The Keycloak console has its own sign-in too. Open the consoles in new tabs.

**Prerequisites**
- **Setup:** S0, and:
  - **`corp-idp`:** http://localhost:8080/realms/corp-idp answers with a small JSON document. If it says "Realm does not exist": ⏸ ask the person to run, from `apps/ProjectTracker`, `docker compose -f docker-compose.yml -f docker-compose.keycloak.yml up -d keycloak`, wait a minute, and check again.
  - **Olive:** on http://localhost:5173/sign-in, **Sign in and ask for my password** as Olive. If Keycloak says "Invalid username or password": ⏸ ask the person to run `.\scripts\dev-setup.ps1` (it creates Olive with a verified email), then try again. Stay signed in as Olive.
  - **Self-service:** signed in as Olive, **Create your organization** (http://localhost:5173/welcome) has **Create an enterprise organization**. If it does not, the deployment lets only System Admins create them: sign in as Sam, gear › **System administration** › **Settings**, search `enterprise`, set **Who May Create Enterprise Organizations** at System to `verified-users`, sign out, and sign in as Olive again.
- **Data:** none. **A new name each run:** the organization is `Acme ` followed by the current local date and time as `MMddHHmm` (on December 20 at 15:30, `Acme 12201530`); its suggested slug is `acme-12201530` and its address `http://acme-12201530.localhost:5173`. Below, `{Acme}`, `{slug}` and `{host}` stand for these. If **Create** says "An organization already uses this slug.", wait a minute and use the new time.
- **Starting mid-part:** the steps are one story; each needs the ones before it. When a run stops halfway, start again at 16.1 with a new name: the half-finished organization stays (see What it leaves behind).

**You end:** Olive, on the shared address; on `{host}`, signed out.

### 16.1 Olive creates the organization (self-service)
1. As Olive, on http://localhost:5173/welcome, **Create an enterprise organization** › its button **Create an enterprise organization**. **Expected:** the dialog **New enterprise organization**: "It gets its own sign-in (an identity provider realm)… its first admin gets an invitation link, which you can also send them yourself."
2. **Organization name** `{Acme}`. **Expected:** **Slug** fills in as `{slug}`, with "Its address: {host}" under it.
3. **First admin's email** `robertsbeck1979+acme-admin@gmail.com`, **Create**. **Expected:** "Enterprise organization {Acme} created. An invitation was sent to its first admin, robertsbeck1979+acme-admin@gmail.com.", "Its address: {host}", "Send this link to the first admin. It is not shown again…", and the field **First admin's link** with a value starting `{host}/invite/`. **Copy link** (the field says "Copied.", or selects the link: copy it yourself) and keep the link. **Done**.
4. **Expected:** under **Your enterprise organizations**, `{Acme}` with `{host} · First admin robertsbeck1979+acme-admin@gmail.com: Pending.` and a **First admin** button. Olive is not a member: `{Acme}` is not under **Your organizations**.
5. **First admin**. **Expected:** the dialog **First admin of {Acme}**: `robertsbeck1979+acme-admin@gmail.com · Pending`, **Revoke** and **Resend**. **Close** (do not resend: the copied link would stop working).

### 16.2 Ada accepts on the organization's address
1. Open the copied link. **Expected:** the address is `{host}/invite/…`; the page **Invitation**: "Join **{Acme}** as **Tenant Admin**.", with **Accept invitation**.
2. **Accept invitation**. **Expected:** Keycloak's **Register** page under the title `{Acme}` (the organization's realm, not Project Tracker's), with **Username** filled in as `robertsbeck1979+acme-admin@gmail.com`.
3. **Password** and **Confirm password** `Corp123!Corp`, **Email** `robertsbeck1979+acme-admin@gmail.com` (Keycloak fills only the username), **First name** `Ada`, **Last name** `Admin`, **Register**.
4. **Expected:** Keycloak wants to check the email: either "We are sorry… Failed to send email, please try again later." (the dev Keycloak sends real email, and the organization's realm cannot: see Troubleshooting) or **Email verification** (it sent one to Mailpit). Either way, verify it as the Keycloak admin instead, in a new tab: http://localhost:8080/admin/master/console (`admin` / `admin`), the realm list (top left) › `{Acme}` › **Users** › `robertsbeck1979+acme-admin@gmail.com` › **Details**: turn **Email verified** on, clear **Required user actions** (the × in the field), **Save**. **Expected:** "The user has been saved".
5. Back in the first tab, reload the Keycloak page. **Expected:** the app on `{host}`: "You joined {Acme}." with **Session** and **Members**.
6. **Session** and the developer tools' **Session** tab. **Expected:** Ada (Ada Admin, `robertsbeck1979+acme-admin@gmail.com`), **Current tenant** `{Acme}`, **Roles** Tenant Admin, and **Signed in at** a moment ago. Copy her **User id** (for 16.8).
7. Reopen the copied link. **Expected:** "This invitation was already used."
8. On the shared address (http://localhost:5173/welcome), as Olive, reload. **Expected:** `{Acme}`: "Its first admin, robertsbeck1979+acme-admin@gmail.com, has joined. Its admins invite everyone else." and no **First admin** button: from here the organization's own admins take over. In the Keycloak console (admin tab), `{Acme}` › **Realm settings** › **Login**: **User registration** is off (it closed as Ada joined; within a few minutes if Keycloak was slow).

### 16.3 Ada connects Corp in the realm's console
1. Open `{host}` (her **For you** page; the gear has **Organization settings** only on an organization page, not on **Session**), gear › **Organization settings**, which opens on **Sign-in**. **Expected:** no **Join links** under **People** (an enterprise organization has none; `{host}/admin/join-links` says so). **Expected:** **Sign-in for {Acme}**: **Who can join at their first sign-in** (**Anyone the company sign-in lets in…** chosen), an empty **Company sign-in**, and **Open the realm's console**.
2. **Open the realm's console** (a new tab). **Expected:** the Keycloak console signed in as Ada Admin (no password asked: her realm session), "Welcome to {Acme}", and a short menu: **Realm roles**, **Realm settings**, **Identity providers**, **User federation**. No **Clients**, **Users** or **Authentication**: a Tenant Admin may connect identity providers and only look at the rest.
3. **Identity providers**. **Expected:** "To get started, select a provider from the list below." › click the **OpenID Connect v1.0** card.
4. On **Add OpenID Connect provider**: **Alias** `corp` (replace `oidc`), **Display name** `Corp`; **Use discovery endpoint** stays **On**; **Discovery endpoint** `http://localhost:8080/realms/corp-idp/.well-known/openid-configuration` (**Expected:** a green tick in the field); **Client authentication** stays **Client secret sent as post**; **Client ID** `groundup-broker`; **Client Secret** `corp-idp-dev-secret`. **Add**.
5. **Expected:** **Corp**, **Enabled**, with **Settings** and **Mappers**. Under **Jump to section**, **Advanced settings**: turn **Trust Email** on (Corp has verified its employees' emails, so invitations match them), **Save**. **Expected:** "Provider successfully updated". Close the console tab.

### 16.4 Ada names Corp, makes a default role, and opens a project
1. Back on **Sign-in for {Acme}**: **Company sign-in** `corp`, **Save**. **Expected:** "Saved. The next sign-in uses it; members who already joined keep their access."
2. Gear › **Roles** › **New role**: **Name** `Member`, **People in {Acme}**, **Create**. Back on gear › **Roles**: in the box "No default role…", **Set**, **Role** `Member`, **Save**. **Expected:** "Default role: Member. New members who join by signing in get it."
3. Sidebar › **Create project**: **Project name** `Office` (key `OFFI`), **Access** `Open`, **Create**. **Expected:** the project's issues page `{host}/projects/OFFI/issues`: everyone in the organization can work in it.

### 16.5 Ana signs in through Corp, joins, and works
1. Account menu › **Sign out**. **Expected:** `{host}`, signed out, with **Sign in** and, under it, **Sign in with a password account**.
2. **Sign in**. **Expected:** straight to Corp's page (**Corp (dev identity provider)**, "Sign in to your account"), not the organization's: Ada named Corp as the company sign-in.
3. Username `ana`, password `Corp123!Corp`, **Sign In**. **Expected:** back on `{host}`, signed in as Ana Employee (`robertsbeck1979+corp-ana@gmail.com`) in `{Acme}`, with the role **Member**: nobody registered or invited her; Keycloak made her account from Corp's, and the app made her a member with the default role.
4. Open `{host}/projects/OFFI/issues`, **Create issue**, **Title** `Printer on floor 3 jams`, **Create**. **Expected:** the issue in the list.
5. Account menu › **Sign out**. **Expected:** "You are signed out."; **Sign in** now shows Corp's form empty again (her Corp session ended too). Go back to `{host}/sign-in`.

### 16.6 Invited people only
1. **Sign in with a password account**. **Expected:** the organization's own sign-in page (title `{Acme}`), not Corp's. Sign in as Ada: `robertsbeck1979+acme-admin@gmail.com` / `Corp123!Corp`. This is the way back for an admin when the company's sign-in is misconfigured or down.
2. **Project Tracker** (top left), then gear › **Sign-in**: **Invited people only**, **Save**. **Expected:** "Saved…".
3. Gear › **Invitations** › **Invite**: **Emails** `robertsbeck1979+corp-ben@gmail.com` and, on a second line, `robertsbeck1979+corp-guest@gmail.com`; **Role** `Member (default for new members)`; **Send 2 invitations**. **Expected:** "All 2 invitations were sent.", a note to copy each link now, both rows **Invited**, each with its link. Copy Ben's (**Link for robertsbeck1979+corp-ben@gmail.com** › **Copy link**). **Done**.
4. Account menu › **Sign out**.
5. Open Ben's link with its address changed to the shared one: replace `{slug}.localhost:5173` with `localhost:5173` (`http://localhost:5173/invite/…`). **Expected:** the page moves by itself to `{host}/invite/…` and shows "Join **{Acme}** as **Member**.": an enterprise organization's invitation is accepted only on its own address.
6. **Accept invitation**. **Expected:** Corp's sign-in. Username `ben`, **Sign In**. **Expected:** "You joined {Acme}.". Account menu › **Sign out** ("You are signed out.").
7. **Sign in** as `leo` (not invited). **Expected:** "The sign-in did not complete: INVITATION_REQUIRED", "This organization lets in invited people only. Ask one of its administrators to invite you.", and **Sign out**. **Sign out**. **Expected:** Keycloak's **Logging out**, "Do you want to log out?": **Logout**. **Expected:** back on `{host}`: "You are signed out."

### 16.7 A removed member
1. **Sign in with a password account** as Ada. **Project Tracker** (top left), then gear › **Members**. **Expected:** Ada Admin (you) **Active** Tenant Admin · Invitation; Ana Employee **Active** Member · Default role; Ben Employee **Active** Member · Invitation; `robertsbeck1979+corp-guest@gmail.com` **Pending** Member · Invitation.
2. Click Ana's row › **Remove from {Acme}** › **Remove member**: **Remove**.
3. Account menu › **Sign out**. **Sign in** as `ana`. **Expected:** "The sign-in did not complete: ACCESS_REMOVED", "Your access to this organization was removed…". **Sign out** › **Logout**.

### 16.8 Ada's two accounts become one
1. **Sign in** (Corp) as `acme-admin` / `Corp123!Corp`. **Expected:** Keycloak's **Account already exists**: "User with email robertsbeck1979+acme-admin@gmail.com already exists. How do you want to continue?" with **Review profile** and **Add to existing account**.
2. **Add to existing account**. **Expected:** Keycloak tries to confirm by email: "We are sorry… Failed to send email" (real email in dev, see 16.2 step 4) or an email-sent page. Either way: **Try Another Way** › **Select login method**: **Username and password** ("Link your account by logging in.").
3. Password `Corp123!Corp` (Ada's password account), **Sign In**. **Expected:** back on `{host}`, signed in.
4. Developer tools › **Session**. **Expected:** the **User id** copied in 16.2 step 6, and Tenant Admin: her Corp account was linked to her password account, so she is the same person, not a second user. Account menu › **Sign out**.

### 16.9 Leo leaves the company
1. In the Keycloak console as the admin (http://localhost:8080/admin/master/console), the realm list › **Corp (dev identity provider)** › **Users** › `leo`: switch **Enabled** off. **Expected:** "Disable user?": **Disable**.
2. Signed out, open `{host}`: Corp's sign-in opens at once (an enterprise organization's own address goes to its company sign-in, GU-167). Sign in as `leo`. **Expected:** Corp's page says "Account is disabled, contact your administrator." and stays on Corp: someone the company removes cannot sign in. (Someone already signed in keeps the app's session until `auth.session.absolute-lifetime-minutes` runs out; removing their membership, as in 16.7, ends it at once.)
3. Put Leo back for the next run: in the console, `leo` › switch **Enabled** on.

### 16.10 Sam's way, and refusals
1. As Sam (sign Olive out on http://localhost:5173 first), gear › **System administration** › **Organizations** › **New enterprise organization**: a name `{Acme} Sam`, its suggested slug, **First admin's email** `robertsbeck1979+second-admin@gmail.com`, **Create**. **Expected:** as in 16.1 step 3. **Done**. **Expected:** the organization in the list with an **Enterprise** chip and **First admin**.
2. **First admin** › **Resend**. **Expected:** "The invitation was sent again with a new link." and **First admin's link** with the new link. **Revoke**. **Expected:** "The invitation was revoked; its link no longer works.", **Revoked**. **First admin's email** `robertsbeck1979+third-admin@gmail.com`, **Invite**. **Expected:** "An invitation was sent to robertsbeck1979+third-admin@gmail.com." and its link. **Close**.
3. **New enterprise organization** with the slug `{slug}` again. **Expected:** "An organization already uses this slug." **Cancel**.

**What it leaves behind:** each run's organizations and their realms stay (there is no offboarding yet, GU-126), with their members. The dev limits are 50 enterprise organizations in the deployment (`auth.enterprise.max-organizations`) and 50 per person (`auth.enterprise.max-per-creator`); `.\scripts\dev-reset.ps1` clears everything. Corp's employees are shared by every run, so put Leo back (16.9 step 3).
---
## Part 17: Sign-in Keys (GU-143)

The API proves to Keycloak that it is the API by signing a short message with a private key (`private_key_jwt`); Keycloak holds only the public key, written into each client. GroundUp keeps no client secret and sends none (Keycloak still generates an unused one for each confidential client, and refuses it for these clients). Every sign-in also sends its request to Keycloak server to server first (PAR), so the address the browser follows carries only a one-time reference. Keys are replaced on a date, or at once with **Rotate now**, and a new key is always published to every client before it is used, so no sign-in fails. The provisioning client (which creates enterprise realms) has its own key, which only a Keycloak master admin can replace: **Repair with Keycloak admin**, which is also the way back when the clients and the keys get out of step. Scripted in `e2e/sign-in-keys.spec.ts` (17.1 and 17.3 to 17.5, 17.7).

**Prerequisites**
- **Setup:** S0. The Keycloak console (http://localhost:8080, `admin` / `admin`) for 17.1, 17.3, 17.6 and 17.7.
- **Data:** none.
- **Starting mid-part:** every step works on its own; 17.3 and 17.4 look at the key they replace.

**You end:** Sam, at System.

### 17.1 The keys and the clients
1. Sign in as Sam. Gear › **System administration** › **Sign-in keys**. **Expected:** a table with an **Active** key for **Keycloak clients** (ES256, Generated, "Rotates automatically on" a date 90 days after it was created) and one for **Provisioning client** ("Replaced with Repair with Keycloak admin; due" a date). Above it, either "Every client carried the current keys at the last check" or "The clients have not been checked yet".
2. In the Keycloak console, realm `project-tracker` › **Clients** › `project-tracker-app` › **Credentials**. **Expected:** **Client Authenticator** is **Signed Jwt**, and no client secret is shown (Keycloak keeps an unused one internally and refuses it for a Signed Jwt client). **Keys**: **Use JWKS URL** off, the key's id as in the table. **Advanced** › **Pushed authorization request required**: On. `project-tracker-admin` is the same, without PAR; in realm `master`, `project-tracker-provisioning` carries the provisioning key's id.
3. http://localhost:5000/health. **Expected:** `Healthy`.

### 17.2 A sign-in goes through PAR
1. Account menu › **Sign out**. On "You are signed out.", **Sign in and ask for my password**. When Keycloak's sign-in page opens, look at the address. **Expected:** only `client_id=project-tracker-app` and `request_uri=urn:ietf:params:oauth:request_uri:…`; no `state`, `redirect_uri` or `code_challenge`. Copy the whole address, then sign in as Sam. **Expected:** signed in as usual.
2. Open the copied address in a new tab. **Expected:** Keycloak refuses it with an error page instead of signing you in: a `request_uri` works once. Close the tab.
3. Account menu › **Sign out**. **Sign in**, then Keycloak's **Create an account**. **Expected:** Keycloak's **Create an account** form, still through PAR (GU-167: the app has no sign-up of its own; Keycloak's Register page is reached from its sign-in page). Do not register: **« Back to sign in** and sign in as Sam again.

### 17.3 Rotate now
1. As Sam, gear › **System administration** › **Sign-in keys**, **Rotate now**. **Expected:** a dialog explaining that the old key stays published for a few minutes. **Rotate now**. **Expected:** "Key {new id} is Active."; the old key **Retiring**, "No longer signs; still published for sign-ins in flight, then removed."
2. In Keycloak, `project-tracker-app` › **Keys**. **Expected:** both ids.
3. Sign out and sign in again. **Expected:** it works (the code exchange signs with the new key).
4. Optional (it takes about 15 minutes, the grace period and the next background run; check it at the end of the part): reload the page. **Expected:** the old key **Retired**, "Removed from every client."; Keycloak's client carries only the new id.

### 17.4 A key that was exposed
1. **Rotate now**, tick **Remove the old key at once (the key was exposed)**. **Expected:** a warning that a sign-in in progress on another instance may fail once, and the button turns red: **Rotate and remove the old key**. Click it. **Expected:** "… is Active and the old key was removed from every client."; the old key **Retired** at once, and Keycloak's client carries one id.

### 17.5 Bringing your own key
1. **Import a key**. **Expected:** a warning that an imported key is not rotated automatically, and from how many days before its date GroundUp warns. Type this public key into **Private key (PEM)** (a public key is no secret; it cannot sign):
   ```
   -----BEGIN PUBLIC KEY-----
   MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEdrJspzY/FOLSmpGApTxcdITfbp1D
   nAUrcR/G89H0im2ZI+WpRHfcugKHvtPpbmVPJhfCLX3XTlW8q2tFDju40w==
   -----END PUBLIC KEY-----
   ```
   **Import**. **Expected:** "Could not import the key": "That is a PUBLIC KEY, not a private key."
2. Click **Fill with a new test key (development only)**. **Expected:** the field holds a new `-----BEGIN PRIVATE KEY-----` block, made in the browser (nobody else has it; the button is not in a production build). **Import**. **Expected:** "The imported key is Active."; its row **Imported**, "Imported: not rotated automatically. Due" a date 90 days on. Sign out and sign in again: it works.
3. **Rotate now**. **Expected:** the new Active key is **Generated** again: Rotate now is how you go back from an imported key. (A key already in use is refused when imported again; the integration tests cover it, as the page does not keep the key.) By hand, with `openssl`, you can also import your own: `openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256` prints one; a key in the older `EC PRIVATE KEY` format (`openssl ecparam -name prime256v1 -genkey -noout`) is refused with the command that converts it.

### 17.6 When the clients and the keys get out of step
After a database restored from an older backup, or a client changed by hand, the API cannot sign in to put its keys back itself. A Keycloak master admin can, from this page. **Do steps 1 to 3 together:** step 1 breaks new sign-ins until step 3 repairs them. Stay signed in as Sam throughout: his session keeps working, and the repair needs it.
1. In Keycloak, `project-tracker-app` › **Credentials**, set **Client Authenticator** to **Client Id and Secret**, **Save**. In the app's Swagger (http://localhost:5173/swagger), run `POST /auth/login` with no parameters. **Expected:** `502` with `"errorCode": "IDP_ERROR"`: a new sign-in cannot start.
2. Gear › **System administration** › **Sign-in keys**, **Repair with Keycloak admin**, username `admin`, password `wrong`, **Repair**. **Expected:** "Keycloak master admin credentials were rejected by Keycloak." Nothing changed.
3. Password `admin`, **Repair**. **Expected:** "The Keycloak clients carry the current keys again." In Keycloak the client is **Signed Jwt** again, with the current id and PAR required. In Swagger, `POST /auth/login` again. **Expected:** `200` with a `redirectUrl`. Sign out and sign in again: it works.
   If the repair cannot be done, set **Client Authenticator** back to **Signed Jwt** in Keycloak and **Save** (the keys are still on the client); if sign-in still fails, ⏸ **ask the person**.

### 17.7 The provisioning client's key
1. **Repair with Keycloak admin**, `admin` / `admin`, tick **Give the provisioning client a new key**. **Expected:** "The old provisioning key stays on its client until the next repair". **Repair**. **Expected:** "… and the provisioning client has a new key."; a new **Active** **Provisioning client** key, the old one **Retiring**.
2. In Keycloak, realm `master` › `project-tracker-provisioning` › **Keys**. **Expected:** both ids.
3. **Repair with Keycloak admin** again, tick **Give the provisioning client a new key** and **Remove its old key at once (the key was exposed)**, **Repair**. **Expected:** "(the old one was removed)"; the earlier provisioning keys **Retired**, and the client in Keycloak carries one id.
4. Optional: Part 16.1 with a new name. **Expected:** the enterprise organization is created (its realm is made with the new provisioning key).

**Record the result** in `.kiro/specs/phase-10w-signed-client-authentication/tasks.md`, task 10.

---
## Part 18: Events (GU-125)

When something changes, the app records an **event** ("Issue updated, WEB-12") in the same database write as the change, and a worker inside the API hands it to everything that responds to it, retrying one that fails. The **Events** page in the organization's administration lists them: when, what, which record, who, its status (**Waiting**, **Delivered**, **Failed**) and the attempts; clicking one shows its content and each listener's delivery. Organization admins see their organization's events, a System Admin every event. In Development, the sample's **assignment notice** responds to issue events: assigning an issue puts "WEB-12 was assigned to you" under **Notices** on the Mailbox page, and the **Dev tools** on the Events page pause delivery and make a listener fail. **Scripted:** `e2e/events.spec.ts` runs 18.1 to 18.3.

**Prerequisites**
- **Setup:** S0 (the API in Development); S1 as Dana with an organization; S3 a project. Dana is its Tenant Admin, so she holds `events.read` and `events.retry`.
- **Starting mid-part:** each step creates its own issue; 18.2 and 18.3 leave delivery resumed and no failures planned.

### 18.1 An event, and what responds to it (Dana)
1. In the project, **Create issue**: title `First`, **Assignee** Dana, **Create**.
2. Organization settings › **Events**. **Expected:** within a second or two a row **Issue created**, the issue's key, Dana, **Delivered**, attempts 0. (There is also a row for each change the organization made before, for example its roles.)
3. Click the row. **Expected:** beside the list, the listener **IssueAssignedNotice** **Delivered**, and the content: the issue as created, with `"title": "First"`.
4. Change the issue's priority and open its newest event, **Issue updated**. **Expected:** the content's `changes` lists `priority` with its old and new value.
5. Open **Mailbox** (developer tools › **Mailbox**). **Expected:** under **Notices**: "{KEY}-1 was assigned to you: First".

### 18.2 Paused delivery (Dana)
1. On the Events page, **Dev tools** › **Pause delivery**. **Expected:** "Delivery is paused: new events wait."
2. Create an issue `While paused` assigned to Dana. **Expected:** the issue is saved as usual; on the Events page its row is **Waiting**, and the Mailbox has no notice for it.
3. **Resume delivery**. **Expected:** the row becomes **Delivered** and exactly one notice arrives.

### 18.3 A listener that fails, retried (Dana)
1. **Dev tools**: **Listener** IssueAssignedNotice, **Fail the next** `2`, **Make it fail**. **Expected:** the listener shows "(fails next 2)".
2. Create an issue `Fails twice` assigned to Dana, open the Events page and its row. **Expected:** its listener shows **Waiting** with 1, then 2 attempts and the last error "Failed on purpose (Dev tools)"; after about 15 seconds (the retries wait 5, then 10 seconds) **Delivered**.
3. **Expected:** the Mailbox has exactly one notice for it.

A delivery that fails all its attempts (10 by default, over about 45 minutes of waits that double from 5 seconds) becomes **Failed**, and then the event shows **Retry** (try again now) and **Dismiss** (give up; the event counts as Delivered). The integration tests cover those (`IssueOutboxApiTests`, `OutboxPostgresTests`); there is no quick way to reach them by hand.

**Record the result** in `.kiro/specs/phase-11a-outbox/tasks.md`, task 6.

---

## Part 19: Audit (GU-39)

The audit log answers "who changed what, and when". It responds to the same events as Part 18: for every issue and project that is created, changed or deleted, it keeps an entry with who did it, when, the record, and each field's old and new value. The app can also write its own entries for things that are not a field change; Project Tracker writes one when a project's key changes. Entries are kept forever unless the app sets a retention. An issue's **History** (in the issue's panel, after "Created by…") shows its entries as sentences, newest first. The **Audit log** page in the organization's administration lists every entry of the organization, and a System Admin's lists every entry; both need `audit.read`. **Scripted:** `e2e/audit.spec.ts` runs 19.1 to 19.3.

**Prerequisites**
- **Setup:** S0 (the API in Development); S1 as Dana with an organization; S3 a project. Dana is its Tenant Admin, so she holds `audit.read` and the events permissions of Part 18.
- **Starting mid-part:** 19.1 creates its own issue; 19.2 leaves delivery resumed.

### 19.1 History (Dana)
1. In the project, **Create issue**: title `Audited`, **Create**. **Expected:** the issue opens beside the list; within a second or two its **History** shows "Dana created the issue".
2. Set **Priority** to High and **Save**. **Expected:** a new line at the top: "Dana changed Priority from Medium to High", with the time.

### 19.2 Paused delivery (Dana)
1. Organization settings › **Events** › **Dev tools** › **Pause delivery**.
2. Open the issue, set **Status** to In Progress and **Save**. **Expected:** the change is saved; its event is **Waiting** on the Events page; the History has no line for it yet.
3. **Resume delivery** and open the issue again. **Expected:** within a second or two the History shows "Dana changed Status from To Do to In Progress".

### 19.3 The Audit log (Dana)
1. The project's **Settings** › **Details**: change **Key** to a new key and **Save details**. **Expected:** the address uses the new key.
2. Organization settings › **Audit log**. **Expected:** a list of entries: when, who, what, which record, and a sentence; the creations and changes of 19.1 and 19.2 are there.
3. Filter **Action** by `key-changed`. **Expected:** one row: "Dana changed the project key from {OLD} to {NEW}".
4. Click the row. **Expected:** beside the list, the entry's details, with `"newKey": "{NEW}"` in its values and the correlation id of the request that made it.

An entry keeps the person's name and the old and new values as they were at the time, so renaming someone later does not rewrite the past. The integration tests cover what each person may read, a redelivered event adding nothing, a manual entry rolled back with its change, and the retention (`AuditApiTests`, `AuditThroughOutboxTests`, `AuditPostgresTests`).

**Record the result** in `.kiro/specs/phase-11b-audit/tasks.md`, task 5.

---

## Part 20: Object-Level Security (GU-40)

A permission held in a project covers every issue in it; **areas** narrow that. An area is a part of a project (Frontend, Backend › Payments). An issue sits in one area or none. A role given a policy on an area (a **grant**) decides what the role's members may do to that area's issues and the areas inside it, never more than their roles allow. A Deny in the policy wins over every Allow, across roles and further down. The project is in **Explicit** mode: an area's issues are seen only through a grant; issues without an area are seen by everyone who may read the project's issues. An admin sees an area's issues only through a grant too. An issue someone may not see does not exist for them. **Scripted:** `e2e/object-security.spec.ts` runs the setup and 20.1 to 20.6 (without 20.1 step 3); 20.7 is by hand.

**Prerequisites**
- **Setup:** S0; S1 as Ann with an organization. Ann creates the role `Member` for people in the organization (Part 7.2) and two policies on **Policies** (Part 12): `Issue worker` (`projects.issues.read`, `create`, `update`) and `Issue reader` (`projects.issues.read`).
- Dana and Carl join the organization with `Member` (Part 7.3). Ann creates the project `Shop` (S3), and on its **Members** page adds Dana with **Project Member** and Carl with **Project Viewer**.

### 20.1 Areas (Ann)
1. **Project settings** › **Areas**. **Expected:** "Who can see issues" says Explicit and that grant changes count at once; no areas yet.
2. **Add area** `Frontend`, then `Backend`. Select **Backend**, **Add inside** `Payments`. **Expected:** the tree shows Frontend, Backend and Payments under it; Payments' path is "Backend › Payments".
3. Try **Add area** `frontend`. **Expected:** "Another area here has this name."

### 20.2 Grants (Ann)
1. Select **Frontend**, **Grant…**: Role **Project Member**, Policy **Issue worker**, **Grant**. **Expected:** the row "Project Member, Issue worker, This area" with **Revoke**.
2. The same on **Backend**. Select **Payments**. **Expected:** the grant is listed "from Backend", without Revoke (it is changed where it was made).

### 20.3 Issues in the areas (Ann, Dana)
1. Ann: **Create issue** `Readme`. **Expected:** the dialog's **Area** offers only No area (she has no grant on an area).
2. Dana: **Create issue** `Login button` in **Frontend**, and `Refund` in **Payments**. **Expected:** both are created; the list has an **Area** column.
3. Ann's list. **Expected:** only `Readme`: as the project's admin she still needs a grant.

### 20.4 Carl (Project Viewer)
1. Carl opens the project's issues. **Expected:** only `Readme`.
2. Carl opens the address of `Refund` (`…/issues?selectedIssue={KEY}-3`). **Expected:** "{KEY}-3 does not exist, or you cannot open it."
3. Ann: **Areas** › **Backend** › **Grant…** Project Viewer, **Issue reader**. Carl reloads. **Expected:** `Readme` and `Refund` (Backend's grant covers Payments).

### 20.5 The assignee (Dana)
1. Dana opens `Refund` and types `Ann` in **Assignee**. **Expected:** no one: Ann could not see the issue.
2. She picks **Carl** and saves. **Expected:** saved. Moving it to an area Carl cannot see is refused: "Carl cannot see issues in {area}."

### 20.6 The Area filter (Dana)
1. The **Area** column's funnel: tick **Payments**. **Expected:** the chip "Area: Payments"; only `Refund`.

### 20.7 Moves, Denies and the Audit log (Ann, by hand)
1. Ann creates a policy `No update` that denies `projects.issues.update`, grants Project Member **No update** on **Payments**. Dana opens `Refund`. **Expected:** she can read it; **Save** says she may not change this record.
2. Dana moves `Login button` to **Backend**. **Expected:** saved; it shows Backend in the Area column. Carl now sees it.
3. Organization settings › **Audit log**, filter **Action** by `access`. **Expected:** an entry for each grant and revoke ("gave a role a policy on this area").
4. Optional: the project's **Settings**, `security.issue.recompute` to `Deferred`. A new grant then waits: **Areas** shows "1 change waiting." and **Apply**; after Apply the grant counts.

The integration tests cover the rest of the story (Dana, Sam, Carl and Ann over the API, For you, History, the Audit log and the Events page leaving out what the reader may not see, the assignee rule), the framework's modes, single-record grants and a database per case (`ObjectSecurityApiTests`, `AreaApiTests`, `SecuredDocumentsApiTests`, `AccessGrantsApiTests`, `CaseDatabaseSecurityTests`, `HiddenEntriesTests`).

**Record the result** in `.kiro/specs/phase-12-object-security/tasks.md`, task 7.

---

## Parts to Come

| Part | Story | Page |
|---|---|---|
| 4 | GU-88 | Setup wizard (placeholder above) |
| 21 | (none yet) | Sample data: demo projects and issues for the walkthrough (GU-92 retired the old Customers, Orders and to-do items) |
| 22 | GU-93 | Diagnostics (health and the event log; the page exists with the checks of Part 1) |

---

## Troubleshooting

| Problem | Solution |
|---|---|
| Keycloak's verification email bounces ("Address not found") for an address like `name+alice@yahoo.com` | Yahoo does not accept plus addresses. Use Gmail plus addresses (`name+alice@gmail.com`), or turn off **Verify email** in the realm (the API guide's 13.7) and use the test users; invitations go to the Mailbox either way. Delete the half-registered user in Keycloak before retrying |
| After Keycloak's **Create an account** and verifying the email, you are not signed in, or the app says "The sign-in took too long (over 30 minutes)" | The email's link was opened in another browser or device (Keycloak verified the email but had no registration there to finish), or more than 30 minutes went by. The account exists and is verified: sign in, then on **Session** use **Create an organization** (ARCHITECTURE.md, Email Verification) |
| Keycloak says "Invalid parameter: redirect_uri" | The realm accepts `localhost:5173` and the hosts `my-test-org`, `second-org` and `e2e-host` `.localhost:5173` (`apps/ProjectTracker/keycloak/realm.json`). Another organization's host needs its own entry there, then a reset (or add it in the Keycloak console) |
| On `{slug}.localhost:5173`, every page asks to sign in again after signing in | The cookie's Domain is `.localhost`, which browsers refuse on subdomains. The API writes host-only cookies for a single-label default domain (GU-117), so this means an API from before that change: rebuild and restart it |
| `dotnet ef database update` fails with "relation ... already exists" on a database from before GU-115 | The migrations were squashed. Reset once (Before You Start, "After GU-115, reset once") |
| The browser opened before the API was ready, and the page says the API is not reachable | Reload once the API's console shows "Now listening on" |
| `npm run dev` fails with "Port 5173 is in use" | Another dev server is running. Stop it; the port is fixed because Keycloak only accepts that address |
| After signing in, the top bar still shows **Sign in** | You signed in through Swagger on port 5000. Use Swagger on port 5173 (step 1.3.1) so the cookie is set for the web app |
| An enterprise organization's realm sends no email: Keycloak says "We are sorry… Failed to send email, please try again later." (at the first admin's registration, or when linking accounts), and the API logged "The shared realm's SMTP server needs a password" | Keycloak never returns an SMTP password, so a new realm copies the shared realm's SMTP settings without it. Set the secret System setting `auth.enterprise.smtp-password` to the SMTP password before creating the organization; for a realm that already exists, enter the password in its **Realm settings** › **Email** in the Keycloak console. The dev Mailpit needs no password |
| A page you added goes to the API instead of the app | Its path starts with a proxied prefix; see the rules in README.md |
