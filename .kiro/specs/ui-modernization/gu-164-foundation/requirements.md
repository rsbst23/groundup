# Requirements: UI foundation: the option A theme, light and dark, Inter, Lucide and the design rules (GU-164)

The first story of the UI modernization (GU-163, `../README.md`). It turns the chosen look, option A (Clean), into
Project Tracker's MUI theme, in a light and a dark version that people can switch between, and writes down the design
rules every UI follows from now on. Pages keep their layout: the top bar, sidebar, settings areas and pages are
rebuilt in the later stories (GU-165 to GU-169). Because today's theme is MUI's default, the theme alone changes how
most of the app looks.

**Today:**
- `src/theme.ts` is `createTheme()` with no options: MUI's default blue, Roboto, uppercase buttons, and light only.
- Roboto comes from `@fontsource/roboto` (4 weights, imported in `main.tsx`).
- 16 icons from `@mui/icons-material` are used, in 21 files (Add, Close, Settings, Search, MoreHoriz, Flag and others).
- The top bar is an MUI `AppBar` in the primary color (blue).
- No design rules are written down; each page styles itself with `sx`.

## Decisions (design discussion with Rob, 2026-12-23)

| # | Decision |
|---|---|
| D1 | **The look is option A**, Clean (`../mockups/png/chosen-*`): neutral greys, one indigo accent, thin borders, quiet shadows, compact. |
| D2 | **Jira decides the organization of things.** When a question is about where something goes, what it is called or how a flow goes, do what Jira does. The look is option A's. |
| D3 | **MUI stays**, with a new theme: no other component library. |
| D4 | **Light and dark ship together**, with a choice of Light, Dark or System that people can switch, and that a demo can show. |
| D5 | **Inter** (`@fontsource-variable/inter`, self-hosted, no CDN) replaces Roboto. **Lucide** (`lucide-react`) replaces `@mui/icons-material`. |
| D6 | **The rules live in `.kiro/steering/ui-design.md`**, with `src/theme.ts` as the single source of the values. |
| D7 | **Body text is 14px**, as in Jira, rather than the mockups' 13px: easier to read, and lists stay compact through their row height and padding. Labels, table headers and secondary text are 12 to 13px. |

## Requirements

### Requirement 1: The theme's values

1. `src/theme.ts` defines option A's values for both color schemes, light and dark, through MUI's color schemes and
   CSS variables: the background (page, surface, subtle, sidebar), text (primary, secondary, disabled), the divider,
   the accent (indigo `#5e6ad2` in light, a lighter indigo in dark), its soft tint, and the status colors (error,
   warning, success, info).
2. It defines the type scale (Inter; 14px body; headings for page titles, section titles and dialogs; 12 to 13px for
   labels, captions and table headers; a monospace stack for keys and code), the spacing unit, the corner radius
   (6px for controls, 8px for cards, menus and dialogs) and the shadows (thin; none in dark, where borders separate).
3. No color, font size or radius in a component is written as a literal when the theme has it: components use the
   theme's values (`theme.palette…`, `theme.vars…`, `sx` theme keys).

### Requirement 2: The components' look

The theme styles MUI's components once, for every page:

1. **Buttons:** sentence case (not uppercase), 32px high by default, the accent for the main action, an outlined
   neutral style for others, a quiet text style; no ripple glow beyond a subtle press.
2. **Inputs and selects:** outlined, small by default (40px high, as Jira's), a visible accent focus ring, field errors
   unchanged.
3. **Tables:** a subtle header row with 12 to 13px muted labels, thin row dividers, a hover tint, compact rows.
4. **Chips:** rounded, small; filter chips with a soft accent tint when set.
5. **Menus, popovers and dialogs:** the surface color, a thin border, the menu shadow, 8px corners, compact items.
6. **Tabs, alerts, tooltips, cards (Paper) and the AppBar:** in option A's style. The AppBar uses the surface color
   with a bottom border instead of the accent fill.
7. Focus is always visible (keyboard users), in both color schemes.

### Requirement 3: Light, dark and system

1. People choose **Light**, **Dark** or **System** (follow the operating system). The default is System.
2. The choice is kept in the browser (local storage) and applies to every tab and on the next visit.
3. The right scheme is applied before the first paint: no flash of the other scheme on load or reload.
4. Until the account menu exists (GU-165), the choice is in today's profile menu, as **Theme** with the three options.
   In GU-165 it moves to the account menu unchanged.
5. Pages outside the shell (Keycloak's pages excepted) follow the same choice: the invitation and join pages, the
   setup wizard, diagnostics and the mailbox.

### Requirement 4: Font and icons

1. Inter is self-hosted from `@fontsource-variable/inter` and is the font of every page; `@fontsource/roboto` is
   removed.
2. Every icon from `@mui/icons-material` is replaced with its `lucide-react` equivalent (same meaning, the same
   accessible label where there is one), and `@mui/icons-material` is removed. Icons MUI's components draw themselves
   (a chip's delete icon, a select's arrow) stay as they are.
3. Icons are 16px in text and buttons and 18px in the top bar, with a 2px stroke, in the text color around them.

### Requirement 5: Accessibility

1. Text and the controls' boundaries meet WCAG 2.2 AA contrast in both schemes: 4.5:1 for body text, 3:1 for large
   text, icons and control borders.
2. Color is never the only signal: statuses keep their words, and error fields keep their messages.
3. The motion preference (`prefers-reduced-motion`) turns off non-essential transitions.

### Requirement 6: The design rules

1. `.kiro/steering/ui-design.md` (always included, like the project rules) says how every UI is built from now on:
   - Jira's organization when in doubt (D2), and the navigation of `../README.md` as the target.
   - The theme is the only source of colors, type, spacing, radius and shadows; no literals in components.
   - Both color schemes are checked for every new page or component.
   - Which component to use for what (buttons and their kinds, inputs, lists, chips, menus, dialogs, tabs, empty and
     loading states), and the icon set (Lucide).
   - Text: sentence case, short labels, the same term for the same thing (Jira's terms when in doubt).
   - Accessibility: contrast, visible focus, labels that tests and screen readers use.
2. `CLAUDE.md` points to it, and `BUILD_PHASES.md` has a section for the UI modernization (GU-163) listing its stories.

### Requirement 7: Tests and checks

1. Vitest covers the color-mode choice (the stored value, System following the operating system, a bad stored value
   falling back to System).
2. An e2e test switches the theme in the profile menu and sees the dark scheme applied, then back, and after a reload
   the choice is kept.
3. All suites pass: GroundUp unit and integration, Project Tracker unit and integration, Vitest, e2e, `tsc` and
   `eslint`. The e2e tests change only where an icon or the profile menu changed.
4. Screenshots of the main pages in both schemes are shown to Rob with the PR (For you, a project's issues, an issue,
   Members, Settings, the Session page).

## Not in this story

- Layout and navigation changes: the top bar, sidebar, gear and account menus, settings areas, sign-in page and
  quick search (GU-165 to GU-169).
- Restyling page content beyond what the theme does (GU-168).
