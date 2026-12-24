# UI design rules

Every UI built on GroundUp (Project Tracker and any other) follows these rules. They come from the UI modernization
(GU-163): the design, its mockups and the target navigation are in `.kiro/specs/ui-modernization/README.md`.

## 1. Organization: do what Jira does

Project Tracker is a Jira-like product. When a question is about where something goes, how things are grouped, what
they are called or how a flow goes, do what Jira does. The look is our own (option A, Clean); the organization is
Jira's. In short:
- **Top bar:** the organization and its switcher, search (`/`, Ctrl K) and + Create in the center, the settings gear
  and the account menu on the right.
- **Sidebar:** your work (For you, Recent, Starred) and Projects, each with a ••• menu (Star project, Project
  settings). No administration in the sidebar.
- **A project:** a header with its name, key, star and •••, and tabs for its views.
- **Settings gear:** a few entries, each opening a settings area (Personal settings, Organization settings, System
  administration). The pages are in the area's own grouped menu, never a long list in the gear.
- **Signed out:** straight to the identity provider's sign-in; organizations are created after sign-up.
- **Addresses never change** when the navigation does.

## 2. Values come from the theme

- `src/theme/` is the only source of colors, type, spacing, radius, shadows and icon sizes (`tokens.ts` the values,
  `components.ts` the MUI component styles).
- In components, no hex colors, `rgb()`, `grey.N`, pixel font sizes or literal radii. Use palette keys in `sx`
  (`text.secondary`, `background.subtle`, `background.sidebar`, `primary.soft`, `primary.onSoft`, `border.control`,
  `divider`), typography variants (`variant="body2"`, `typography: 'caption'`), `fontFamily: 'fontFamilyMono'` for keys
  and code, and `theme.vars` in styled code.
- A new color goes into `tokens.ts` for **both** schemes, with its pair added to `theme.test.ts` (WCAG AA: 4.5:1 for
  text, 3:1 for a control's edge or a focus ring).
- A look that repeats across pages goes into `components.ts`, not into each page's `sx`.

## 3. Both color schemes

- Light, dark and System (the default) are switched by people (the account menu) and must both work.
- Look at every new page or component in light and in dark before calling it done.
- Never assume a white background: use the palette keys above.

## 4. Components: which one for what

- **Buttons:** `variant="contained"` for the one main action of a view (Create, Save, Invite people); `outlined` for
  other actions (neutral, from the theme); `text` for low-emphasis actions (Cancel, Clear). Sentence case labels.
- **Inputs:** `TextField` and `Select` (small by default), with a visible label. Field errors under the field, from
  the API's field errors.
- **Lists:** the shared list table (`src/features/list/ListTable`) with its search, column filters, sorting and paging.
- **Statuses and filters:** `Chip`. A status always has its word, never color alone.
- **Short tasks:** `Dialog`. Long or many-step work gets a page.
- **A thing's views:** `Tabs` on its header (a project's Issues).
- **Menus:** MUI `Menu`; a choice between options is `menuitemradio` with `aria-checked`.
- **Empty, loading and error states:** the components in `src/components` (`ErrorPanel` and the rest), never a blank
  area.

## 5. Icons

- Lucide (`lucide-react`) only; `@mui/icons-material` is blocked by ESLint.
- Sizes from `iconSize` in `tokens.ts`: `inline` (16) in text, buttons and menus; `toolbar` (18) in icon-only buttons.
- An icon-only button has an `aria-label`. An icon that carries meaning (Flagged) has `role="img"` and an
  `aria-label`; decorative icons stay hidden (Lucide's default).
- For a theme color on an icon, wrap it in a `span` with `sx={{ color: … }}`: Lucide icons draw in `currentColor`.

## 6. Text

- Sentence case everywhere (buttons, titles, menu items).
- Short labels; one term for one thing across the app (Jira's term when in doubt: project, issue, member, role).
- An error says what happened and what to do next.
- User-facing strings are kept ready for localization (see the project rules).

## 7. Accessibility

- WCAG 2.2 AA contrast in both schemes (checked by `theme.test.ts` for the theme's colors).
- Focus is always visible (the theme's focus ring); everything works with the keyboard.
- Every control has a name a screen reader and a test can find: tests use `getByRole(…, { name })` and `getByLabel`,
  so a label is part of the interface, not decoration.
- Motion respects `prefers-reduced-motion` (the theme turns transitions off).

## 8. Security

- The color-scheme start-up script is inline in `index.html`. If a Content Security Policy is added, it needs the
  script's hash or a nonce.
