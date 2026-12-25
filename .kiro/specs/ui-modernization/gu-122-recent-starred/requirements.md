# Requirements: Recent and Starred (GU-122)

The fifth story of the UI modernization (GU-163, `../README.md`; the rules in `.kiro/steering/ui-design.md`). It makes the
sidebar's **Recent** and **Starred** work, as Jira's: the projects and issues a person opened lately, and the projects
they starred, with star buttons where a project shows. The sign-in pages (GU-167) and the pages' look (GU-168) come
after.

**Today** (after GU-165, GU-166 and GU-169):
- **The pages:** `/{org}/recent` and `/{org}/starred` are placeholders (`components/Placeholder`), which name the wrong
  story (GU-92).
- **Recent projects:** the project header records a project when it is opened (`shell/recentProjects.ts`,
  `recordRecentProject`), in this browser's local storage, by the project's id, 5 per person and organization. The
  sidebar's Projects list shows them (`SidebarProjects`), and leaves out and forgets one that answers 404 (deleted, or no
  longer open to the person); Delete project forgets it too. Quick search shows them before typing (its Recent group).
- **Recent issues:** nothing records them.
- **Stars:** none. No table, no API, no button; `ProjectHeader` says "No star until GU-122".
- **Storage:** Project Tracker has its own database (`ProjectTrackerDbContext`, 11 migrations). Deleting a project
  removes its issues and areas by a database cascade. GroundUp has no per-person store to reuse.
- **Jira** ([new navigation](https://support.atlassian.com/jira-software-cloud/docs/what-is-the-new-navigation-in-jira/),
  [navigate to your work](https://support.atlassian.com/jira-software-cloud/docs/navigate-to-your-work/)): Recent is the
  spaces, work items, boards, filters and dashboards you visited, edited or created; Starred is what you marked with a
  star (spaces, boards, filters, dashboards); in a menu, starred items come first, then the recently visited ones;
  starred items are oldest first by default.

## Decisions (backlog review with Rob, 2026-12-24; the rule: when in doubt, do what Jira does)

| # | Decision |
|---|---|
| Q1 | **Stars are kept on the server:** a small table in Project Tracker's database (organization, person, project, when) and an API to list, star and unstar. |
| Q2 | **Recent stays in this browser**, as recent projects are today, with issues added. |
| Q3 | **As Jira: stars on projects only.** Issues show in Recent; there is no issue star. |
| Q4 | **Star buttons:** next to the project's name in its header; **Star project** / **Remove star** in the sidebar's ••• menu; on each row of the Projects page. |
| Q5 | **The sidebar's Projects:** starred first, then recent ones that are not starred, 5 in all; View all projects stays. |
| Q6 | **The Recent page:** Projects and Issues, newest first, up to 20 each, with when each was viewed, and **Clear recent**. |
| Q7 | **The Starred page:** the starred projects, oldest first (as Jira), each with **Remove star**; no drag to reorder. |
| Q8 | **What the person can no longer open:** the API leaves out stars of projects they may not read; deleting a project removes its stars; Recent drops what can no longer be opened. |
| Q9 | **Quick search:** its Recent group adds the recent issues. |
| Q10 | **At most 100 stars** per person and organization. |
| Q11 | GU-122 builds the Recent and Starred pages; GU-168 only restyles them. |
| Q12 | **Three PRs:** (1) the stars backend with tests; (2) the star buttons, the Starred page and the sidebar's order; (3) recent issues, the Recent page, quick search's recent issues, and the e2e. |

## Requirements

### Requirement 1: Stars on the server (PR 1)

1. A **star** is a person's mark on a project of the current organization: the organization (tenant), the person (user
   id), the project's id and when it was starred. A person stars a project once (a second star changes nothing).
2. `GET api/stars/projects`: the current person's starred projects in the current organization, **oldest star first**,
   each with the project's id, key and name as they are now and when it was starred. Projects the person may no longer
   read are left out (the same read check as `GET api/projects/{id}`); they stay stored, so they come back if the
   person's access does.
3. `PUT api/stars/projects/{projectId}`: stars the project. 404 when the project does not exist in the organization or
   the person may not read it (as `GET api/projects/{id}`). Starring one already starred answers 200 with nothing
   changed.
4. `DELETE api/stars/projects/{projectId}`: removes the star. Removing one that is not there answers 200 as well, as the app's other deletes (the
   button's goal is reached either way).
5. At most **100** stars per person and organization: the 101st answers 400 with a field error ("You can star up to 100
   projects. Remove a star first.") and the error code `STAR_LIMIT_REACHED`.
6. Stars are only ever the caller's own: no API reads or changes another person's. Every query is filtered by the
   organization (the repository's tenant filter) and by the person.
7. Deleting a project removes its stars (a database cascade, as its issues). Deleting a person's membership leaves their
   stars, which the read check then hides (Requirement 1.2).
8. The layers stay: a thin controller, the service decides access and the limit, the repository queries. A migration
   adds the table, with a unique index on (tenant, user, project).
9. Tests: unit (the service: star, star again, the limit, a project the person may not read, unstar, unstar again) and
   integration (two people, two organizations, the read check, the cascade on delete, the order, the limit, the HTTP
   codes).

### Requirement 2: Star buttons (PR 2)

1. **A project's header:** a star button next to its name, as Jira's. Named **Star project** (an empty star) or
   **Remove star** (a filled star), with `aria-pressed`, and a tooltip with the same words.
2. **The sidebar's ••• menu** of each project: **Star project** or **Remove star**, before Project settings.
3. **The Projects page:** a star button on each row, named **Star {project}** or **Remove star from {project}**.
4. A click changes the star at once on screen (optimistic), and every star button and list follows. If the server
   refuses, the change is undone and a short message says why (the limit, or the project is gone).
5. Everyone who can open a project can star it; there is no permission for it.
6. The filled star uses a color from the theme (`tokens.ts`, both schemes, with its contrast pair in `theme.test.ts`, 3:1
   as an icon); the state is also in the button's name and `aria-pressed`, never in color alone.

### Requirement 3: The sidebar's Projects (PR 2)

1. The list shows the **starred** projects first (oldest star first, as the Starred page), then the **recent** projects
   that are not starred (newest first), **5 in all**. View all projects stays below them.
2. A starred project shows a small filled star, as Jira's; its ••• menu has Remove star.
3. With neither, it shows the first projects as today.
4. A project that is gone or closed to the person is left out, as today.

### Requirement 4: The Starred page (PR 2)

1. `/{org}/starred` (address unchanged), titled **Starred**: the person's starred projects, oldest star first (as
   Jira), each with its avatar, name and key (a link to its Issues) and a **Remove star** button.
2. Empty: "Projects you star show here. Star a project from its header or its ••• menu." and a link to View all
   projects.
3. Loading and errors use the components in `src/components`.

### Requirement 5: Recent issues (PR 3)

1. Opening an issue's page (`/{org}/browse/{KEY}`) or opening it in a list's side panel records it as recent in this
   browser: its id, key, title and project's name as shown, and when, per person and organization, by the issue's
   id (so a key change keeps one entry).
2. Up to **20** recent issues and **20** recent projects are kept (projects were 5); the sidebar still shows 5.
3. Each recent project also keeps when it was opened, so the Recent page can say when.
4. An issue that answers 404 when shown (deleted, or no longer open to the person) is left out and forgotten, as
   projects are.
5. Recent is the browser's (Q2): another browser has its own; signing out keeps it for the next sign-in of the same
   person.

### Requirement 6: The Recent page (PR 3)

1. `/{org}/recent` (address unchanged), titled **Recent**, with two sections: **Projects** and **Issues**, newest first,
   up to 20 each.
2. A project row: its avatar, name and key (a link to its Issues) and "Viewed {time ago}". An issue row: its key, title
   and project (a link to the issue's page) and "Viewed {time ago}".
3. **Clear recent** empties both lists (after a confirmation dialog: "Clear your recent projects and issues in this
   browser?"). It also empties the sidebar's recent part and quick search's Recent group.
4. Empty: "Projects and issues you open show here."
5. A row that is gone or closed to the person is left out and forgotten (Requirement 5.4).

### Requirement 7: Quick search's Recent group (PR 3)

1. Before typing, the Recent group shows the recent projects and issues, newest first, 5 in all, as rows of their kind
   (issues as issue rows). The Pages group stays below it.

### Requirement 8: Both schemes, devices and text

1. Colors, type and sizes come only from `src/theme/`; light and dark both work.
2. On a phone the pages are one column and the star buttons keep a target of at least 40px.
3. Sentence case; user-facing strings are kept in one place per file, ready for localization; "time ago" uses the
   browser's `Intl.RelativeTimeFormat`.

### Requirement 9: Accessibility and tests

1. Every star button has a name a test can find (Requirement 2) and `aria-pressed`; the pages' sections are regions named
   by their headings; Clear recent's dialog is named.
2. Vitest: the recent lists (record, move to front, cap at 20, forget, clear, parse old data with no times), the
   sidebar's order (starred, then recent not starred, 5), time-ago text, the star query keys by organization.
3. .NET: Requirement 1.9.
4. e2e (in the style of `e2e/settings-areas.spec.ts`): star from the header, the sidebar's ••• and the Projects page, and
   remove it; the sidebar puts a starred project first; the Starred page lists and removes; a member who loses access no
   longer sees the star; a deleted project's star is gone; opening issues fills Recent, newest first, and Clear recent
   empties it; quick search shows recent issues before typing.
5. All suites pass; screenshots of the Starred and Recent pages and the star buttons in both schemes, and on a phone.

## Not in this story

- Starring issues, boards or filters (Q3), and reordering stars by dragging (Q7).
- Recent kept on the server, or across browsers (Q2).
- "Worked on" (issues the person changed) and Jira's For you tabs.
- The pages' final look (GU-168); the sign-in pages (GU-167).
