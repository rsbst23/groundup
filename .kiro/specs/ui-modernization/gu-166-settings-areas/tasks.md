# Tasks: settings areas (GU-166)

Requirements (Q1 to Q9) and design approved (2026-12-24). One numbered task at a time, then stop for Rob's review.
Branch: `ui/gu-166-settings-areas` (PR 1), then `ui/gu-166-system-personal` from it (PR 2).

**Gap analysis:** design §15 (G1 to G8), applied below. Also:
- No package is added; if one is, restart the dev server before e2e (a stale optimized dependency gives a blank page).
- The demo scripts (`demo/`) are not kept working now; GU-171 updates them.
- Until PR 2, the gear keeps the name `Administration` and its System list, so the System helpers keep working.

## PR 1: the settings layout, Organization settings, Project settings and GU-162

- [x] 1. The areas' contents
  - [x] 1.1 `settingsAreas.ts`: `AreaPage`, `AreaGroup`, `SettingsArea`; `organizationArea` and `projectArea` (design
        §3: groups, icons, permissions, enterprise / standard / child rules, Join links left out in an enterprise
        organization), `firstPage`, `isOrganizationAdmin` (Q9)
  - [x] 1.2 `useSettingsArea` (design §2) and the route test: every `admin` route and `/session` maps to an area
  - [x] 1.3 The selection rule for entries (exact, or the entry's path and a `/`) as a pure function, with
        `canonicalPathname`
  - [x] 1.4 Vitest: an enterprise, a standard and a child organization; a person with only some permissions; Q9 (a
        member with Projects and Settings only is not an admin); a project with and without Access; `firstPage`; the
        selection rule on the detail pages (G6) and `settings` vs `settings-definitions`
  - [x] 1.5 `tsc`, `eslint`, Vitest green (no UI change yet)

- [x] 2. The menu and the layout
  - [x] 2.1 `SidebarLink` gets `selectPrefix`; `SettingsMenu` (design §4): Back, title and name, groups with
        headings, collapsed mode with tooltips, the loading rule, `onNavigate` (G3)
  - [x] 2.2 `ShellLayout` (design §5): the area's menu in place of the sidebar, the shared collapse state and phone
        drawer; no project header on a project's settings pages
  - [x] 2.3 `ProjectHeader`'s Project actions: Project settings (D11 rule) and Delete project (design §7)
  - [x] 2.4 `GearMenu`: the Organization section becomes the **Organization settings** entry, by Q9, once the
        permissions are known (G4); System unchanged
  - [x] 2.5 `shellLinks.ts`: remove `organizationItems` and `projectItems` and their tests once unused
  - [x] 2.6 e2e: `openArea` through the areas (design §13); the specs that open the gear's Organization items or check
        a disabled item change to the menus (absent instead of disabled, Q2)
  - [x] 2.7 All suites green; a look in light and dark, wide, collapsed and phone

- [x] 3. GU-162, the new e2e and the docs
  - [x] 3.1 `JoinLinksPage` in an enterprise organization: the information panel, no join-link request (design §12)
  - [x] 3.2 `JoinLinkService.cs`: the stale comment (no behavior change; .NET build and the auth unit tests)
  - [x] 3.3 `e2e/settings-areas.spec.ts` (design §13, PR 1 part): Tenant Admin's groups in order and Back; a role's
        page selects Roles; a member with only some permissions; Ada in Acme (no Join links, the page's message);
        Project settings from the header and the sidebar; collapsed and phone; an organization's own host
  - [x] 3.4 `TESTING.md` and `e2e/README.md` for the organization and project steps (G1)
  - [x] 3.5 All suites green; screenshots of Organization settings and Project settings in both schemes, wide,
        collapsed and phone
  - **Stop: Rob reviews. Open PR 1.**

## PR 2: System administration, Personal settings and the three-entry gear

- [ ] 4. System administration and the gear
  - [ ] 4.1 Tokens `system.soft` and `system.onSoft` in both schemes, with their pairs in `theme.test.ts` (4.5:1)
  - [ ] 4.2 `systemArea` (design §9: groups, Setting definitions) and the band in `SettingsMenu`, collapsed too
  - [ ] 4.3 `lastOrganization.ts` (design §8) and Back to your work, hidden when there is nowhere to go (G2)
  - [ ] 4.4 "Settings definitions" becomes "Setting definitions" (design §11)
  - [ ] 4.5 `GearMenu`: Personal settings, Organization settings, System administration; named **Settings** (design
        §6); remove `systemItems`
  - [ ] 4.6 Vitest (the System area, the last organization) and e2e: `openArea`'s System branch and the specs that
        name the gear `Administration`; System administration in `settings-areas.spec.ts` (band, groups, Back)
  - [ ] 4.7 All suites green

- [ ] 5. Personal settings and the Session tab
  - [ ] 5.1 `personalArea`; `/session` in the settings layout as Personal settings › Profile
  - [ ] 5.2 `SessionDetails` split into `ProfileDetails` (Name, Email, Default scope, Make this my default) and the
        developer panel's **Session** tab (design §10); `DeveloperPanel`'s tabs with state
  - [ ] 5.3 e2e: `scope-per-tab.spec.ts` reads the tab's scope from the Session tab; Personal settings and the
        Session tab in `settings-areas.spec.ts`
  - [ ] 5.4 `TESTING.md` and `e2e/README.md` for System and Personal (G1); `BUILD_PHASES.md` (G8)
  - [ ] 5.5 All suites green; screenshots of System administration and Personal settings in both schemes, wide,
        collapsed and phone
  - **Stop: Rob reviews. Open PR 2.**
