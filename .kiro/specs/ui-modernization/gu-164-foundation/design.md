# Design: UI foundation (GU-164)

Requirements: `requirements.md` in this folder (approved by Rob, 2026-12-23, with D7: 14px body text).

## 1. Where things go

```
apps/ProjectTracker/ProjectTracker.Web/
  src/theme/
    colorSchemeConfig.ts   the attribute and storage keys the theme and the start-up script share (no React, no MUI)
    tokens.ts              option A's values: the two palettes, type, radius, shadows (plain objects)
    components.ts          the MUI component styles (theme.components)
    theme.ts               createTheme(...) from the two above; the type augmentations
    contrast.ts            WCAG contrast of two colors (for the test, and for anyone adding a color)
    theme.test.ts          the contrast pairs in both schemes; the start-up script's keys
  src/features/shell/ProfileMenu.tsx   the Theme choice (Light, Dark, System)
  src/main.tsx             Inter instead of Roboto; ThemeProvider with the color schemes
  vite.config.ts           a small plugin that puts MUI's start-up script into index.html
  e2e/theme.spec.ts        switching, reload, System following the operating system
.kiro/steering/ui-design.md  the design rules (always included)
```

`src/theme.ts` (today one line) is replaced by `src/theme/theme.ts`; its one importer, `main.tsx`, changes with it.

## 2. The values (tokens.ts)

The palettes are option A's (`../mockups/build.mjs`, `options.a` and `aDark`), adjusted where a pair missed WCAG AA.
Contrast is against the color the text sits on; the test (§8) checks every pair.

| Token (MUI key) | Light | Dark | Use |
|---|---|---|---|
| `background.default` | `#ffffff` | `#101012` | the page |
| `background.paper` | `#ffffff` | `#161618` | cards, menus, dialogs, inputs |
| `background.subtle` (new) | `#fafafa` | `#1a1a1d` | table headers, list footers, code blocks |
| `background.sidebar` (new) | `#f7f7f8` | `#141416` | the sidebar and settings menus (GU-165) |
| `text.primary` | `#18181b` (17.7:1) | `#ededf0` (15.5:1) | body text |
| `text.secondary` | `#63636b` (6.0:1; 5.7:1 on subtle) | `#a1a1aa` (7.1:1; 6.8:1 on subtle) | labels, captions, table headers |
| `text.disabled` | `#a1a1aa` | `#5c5c64` | disabled controls (no contrast rule) |
| `divider` | `#e7e7ea` | `#2a2a2f` | borders between things (decorative, no contrast rule) |
| `border.control` (new) | `#8a8a93` (3.4:1) | `#6b6b74` (3.4:1) | the edge of an input or select (WCAG 1.4.11, 3:1) |
| `primary.main` | `#5a66cf` (5.0:1; 4.6:1 on the sidebar) | `#8b93ec` (6.4:1) | the accent: main buttons, links, focus, selection |
| `primary.contrastText` | `#ffffff` (5.0:1) | `#0f1024` (6.7:1) | text on the accent |
| `primary.soft` (new) | `#eef0fb` | `#22243a` | the accent's tint: set filters, selected rows |
| `primary.onSoft` (new) | `#4b55c4` (5.5:1 on soft) | `#8b93ec` (5.4:1 on soft) | text on the tint (the accent itself is 4.1:1 on it in light) |
| `error.main` | `#d92d20` (4.8:1) | `#f97066` (6.5:1) | errors |
| `warning.main` | `#b54708` (5.4:1) | `#fdb022` (9.8:1) | warnings |
| `success.main` | `#067647` (5.7:1) | `#47cd89` (8.9:1) | success, Done, Active |
| `info.main` | `#2f4fc7` (6.9:1) | `#84a9ff` (7.8:1) | information, In Progress |
| `action.hover` | `rgba(24,24,27,.04)` | `rgba(237,237,240,.06)` | hover tint |
| `action.selected` | `rgba(24,24,27,.07)` | `rgba(237,237,240,.10)` | selected items |

Option A's `#71717a` grey is darkened to `#63636b` so secondary text passes with a margin on every light background
(page, subtle, sidebar). Option A's `#5e6ad2` is darkened a little to `#5a66cf` so links pass on the sidebar's grey (4.4:1 before). The dark accent is lighter than the light one so that it reads as text on a dark
surface; text on it is dark.

**Type** (Inter Variable; `system-ui, 'Segoe UI', sans-serif` until it loads):

| Variant | Size / line | Weight | Use |
|---|---|---|---|
| `h4` | 24 / 32 | 600 | a page's title where it is the only heading |
| `h5` | 20 / 28 | 600 | page titles |
| `h6` | 16 / 24 | 600 | section titles, dialog titles |
| `subtitle1` | 14 / 20 | 600 | a list item's name |
| `subtitle2` | 13 / 18 | 600 | small headings |
| `body1` | 14 / 20 | 400 | text (D7) |
| `body2` | 13 / 18 | 400 | secondary text, table cells' second line |
| `caption` | 12 / 16 | 400 | captions, helper text |
| `overline` | 11 / 16 | 600, uppercase, 0.04em | menu and sidebar section labels |
| `button` | 14 / 20 | 500, no uppercase | buttons |

h1 to h3 keep MUI's sizes scaled down (32, 28, 24) and are not used by pages. A custom key
`typography.fontFamilyMono` (`ui-monospace, 'Cascadia Code', Consolas, monospace`) is for keys, ids and code:
`sx={{ fontFamily: 'fontFamilyMono' }}` resolves it from the theme.

**Shape:** `shape.borderRadius` = 6 (controls); cards, menus and dialogs 8 (in their styles).
**Spacing:** MUI's 8px unit, unchanged (pages already use it).
**Shadows:** light: index 1 `0 1px 2px rgba(16,16,20,.05)`, index 2 `0 1px 3px rgba(16,16,20,.08)`, index 8 (menus)
`0 12px 32px rgba(16,16,20,.14)`, the rest MUI's softened. Dark: components use a border instead of a shadow
(`theme.applyStyles('dark', …)` in their styles), as the mockups do.

**Type augmentations** (theme.ts): `TypeBackground` gets `subtle` and `sidebar`; `PaletteColor` and
`SimplePaletteColorOptions` get `soft` and `onSoft`; `Palette` gets `border.control`; `TypographyVariants` gets `fontFamilyMono`. So `bgcolor: 'background.subtle'`
and `theme.vars.palette.primary.soft` are typed.

## 3. The components' look (components.ts)

All in `theme.components`, with `theme.vars` (CSS variables) so one style serves both schemes:

| Component | Style |
|---|---|
| `MuiCssBaseline` | Inter, the page background, `font-feature-settings` for tabular numbers in tables; under `prefers-reduced-motion: reduce`, transitions and animations off |
| `MuiButtonBase` | `disableRipple`; `:focus-visible` gets a 2px accent outline, offset 2px (every button, icon button, menu item and tab) |
| `MuiButton` | `disableElevation`; no uppercase; 32px high (small 28, large 40); radius 6. *contained*: the accent. *outlined*: a neutral border (`divider`) and `text.primary`, hover `action.hover` (the mockups' secondary buttons; outlined error buttons stay red). *text*: the accent's color |
| `MuiIconButton` | radius 6; hover `action.hover` |
| `MuiOutlinedInput` | radius 6; border `border.control`, hover `text.secondary`, focus 2px accent; `background.paper` |
| `MuiTextField`, `MuiSelect`, `MuiAutocomplete`, `MuiFormControl` | `size: 'small'` by default (MUI's small input is 40px high, as Jira's; shorter would put the floating label off center) |
| `MuiTableCell` | head: `background.subtle`, `text.secondary`, 13px, 500; body: 14px, padding 8px 12px; borders `divider` |
| `MuiTableRow` | `hover` tint `action.hover`; selected `primary.soft` |
| `MuiChip` | radius 6, 24px (small 22), 500; `outlined` with `divider`; `color="primary"` uses `primary.soft` with `primary.onSoft` text |
| `MuiPaper` | no background image (MUI's dark overlay off); elevation 1 = a `divider` border plus shadow 1 in light, the border alone in dark; radius 8 |
| `MuiCard` | as Paper |
| `MuiPopover`, `MuiMenu` | paper with a `divider` border, shadow 8 (light), radius 8, 4px padding |
| `MuiMenuItem` | 14px, 32px high, radius 6, 0 4px margin; selected `action.selected` |
| `MuiListItemButton` | radius 6; selected `action.selected`, 600 |
| `MuiDialog` | paper radius 8, `divider` border; title 16/600 |
| `MuiTabs`, `MuiTab` | indicator 2px accent; tabs no uppercase, 500, 40px high, `text.secondary`, selected `text.primary` |
| `MuiAlert` | radius 8; standard alerts a soft tint with a border of the same hue |
| `MuiTooltip` | `#18181b` in light and `#ededf0` in dark, 12px, radius 6 |
| `MuiAppBar` | `color: 'inherit'`, `elevation: 0` by default; `background.paper`, a bottom `divider` border, `text.primary` |
| `MuiLink` | the accent; underline on hover |
| `MuiDivider` | `divider` |

`ShellLayout`'s `AppBar` sets no color, so the default applies; its `zIndex` stays.

## 4. Light, dark and system

**The theme:** `createTheme({ cssVariables: { colorSchemeSelector: 'data' }, colorSchemes: { light: {...}, dark: {...} }, ... })`.
With `'data'`, MUI marks the page with `data-light` or `data-dark` on `<html>` and writes each scheme's values as CSS
variables under that selector. `ThemeProvider` gets `defaultMode="system"` and `disableTransitionOnChange` (no
transition flicker when switching). `CssBaseline` gets `enableColorScheme`, so scroll bars and form controls follow.

**The choice:** MUI's `useColorScheme()` gives `mode` (`light`, `dark` or `system`) and `setMode`. MUI keeps it in
local storage under `mui-mode` (and the resolved scheme under `mui-color-scheme`), shares it across tabs through the
`storage` event, and falls back to the default when the stored value is not one of the three. These keys and the
attribute are in `colorSchemeConfig.ts`, passed to both the theme provider and the start-up script, so they cannot
drift apart.

**No flash (Requirement 3.3):** in a single-page app React renders after the HTML has painted, so MUI's
`InitColorSchemeScript` component would run too late. A Vite plugin (`colorSchemeScript()` in `vite.config.ts`)
renders that component once with `react-dom/server`'s `renderToStaticMarkup`, with the options from
`colorSchemeConfig.ts`, and inserts the resulting inline `<script>` right after `<meta charset>` (`transformIndexHtml`; the
charset must stay in the page's first 1024 bytes, and the build fails if it is missing), in
dev and in the build. It reads the stored mode before anything paints and sets the attribute. `index.html` also gets
`<meta name="color-scheme" content="light dark">`, so the blank page before the app loads is already dark in dark
mode.

- *Rejected:* a hand-written script in `index.html` (it must repeat MUI's storage format and would drift on an MUI
  upgrade); rendering `InitColorSchemeScript` inside the app (too late in a single-page app).
- *Content Security Policy:* there is none today. If one is added, the script needs its hash or a nonce; noted in the
  steering file.

**Per address:** the choice is kept per origin, so `localhost:5173` and `acme.localhost:5173` keep their own. A
per-person preference stored on the server belongs to user preferences (GU-131).

**The switch (Requirement 3.4):** `ProfileMenu` gets a **Theme** section (an `overline` label) with three items,
**Light**, **Dark** and **System**, each `role="menuitemradio"` with `aria-checked` and a check icon on the current
one. Choosing one calls `setMode` and closes the menu. Before MUI has read the stored mode (`mode` undefined on the
first render), System shows as checked. GU-165 moves the section to the account menu.

Signed-out pages have no profile menu; they follow the stored choice or the operating system.

## 5. Font and icons

**Font:** `main.tsx` imports `@fontsource-variable/inter` (one file with every weight) instead of the four Roboto
files; `package.json` swaps `@fontsource/roboto` for `@fontsource-variable/inter`. The family name is `Inter Variable`.

**Icons:** `lucide-react` replaces `@mui/icons-material`:

| MUI | Lucide | | MUI | Lucide |
|---|---|---|---|---|
| AccountCircle | CircleUserRound | | InfoOutlined | Info |
| Add | Plus | | MoreHoriz | Ellipsis |
| ChevronRight | ChevronRight | | OpenInFull | Maximize2 |
| Close | X | | OpenInNew | ExternalLink |
| ContentCopy | Copy | | Refresh | RefreshCw |
| DeleteOutlined | Trash2 | | Search | Search |
| ExpandMore | ChevronDown | | Settings | Settings |
| FilterList | ListFilter | | Flag | Flag |

Lucide draws in `currentColor` with a 2px stroke. Sizes come from `iconSize` in `tokens.ts`: `inline` 16 (text,
buttons, menus) and `toolbar` 18 (icon buttons in the top bar). Lucide icons are `aria-hidden` by default; the icon
buttons that wrap them keep their `aria-label`s. The e2e test that clicks a chip's `CancelIcon` is unaffected: that icon
belongs to MUI's `Chip`, not to `@mui/icons-material`.

`eslint.config.js` adds `no-restricted-imports` for `@mui/icons-material`, so it cannot come back.

## 6. The literals

The four style literals become theme values:
- `RequestInspector` and the audit and event pages' code blocks: `bgcolor: 'background.subtle'`,
  `fontFamily: 'fontFamilyMono'`, `typography: 'caption'` instead of `grey.100` (light grey in both schemes, so
  unreadable in dark) and `fontSize: 12`.
- `SettingPage`'s title: `variant="h6"` without `fontSize: 16` (h6 is 16px now).
- The nine `fontFamily: 'monospace'` become `'fontFamilyMono'` in `sx` (resolved from `theme.typography`); the two in a
  plain `style` (`ImportClientKeyDialog`, `ValueEditor`) use the `fontFamilyMono` constant from `tokens.ts`.

## 7. The design rules (.kiro/steering/ui-design.md)

Always included, next to `groundup-rules.md`. Short and checkable:
1. **Organization:** Jira's when in doubt (where things go, what they are called, how a flow goes). The target
   navigation is `.kiro/specs/ui-modernization/README.md`.
2. **Values:** `src/theme/` is the only source of colors, type, radius, shadows and icon sizes. No hex, `rgb`,
   `grey.N` or pixel font sizes in components; use palette keys (`text.secondary`, `background.subtle`,
   `primary.soft`), typography variants and `theme.vars`. A new color goes into `tokens.ts` for both schemes with its
   contrast checked by `theme.test.ts`.
3. **Both schemes:** every new page or component is looked at in light and dark.
4. **Components:** which to use for what: contained button for the one main action of a view, outlined for others,
   text for low-emphasis actions; `TextField` and `Select` (small); the shared list table for lists; chips for
   statuses and filters; `Dialog` for short tasks; tabs for a thing's views; the empty, loading and error components
   in `src/components`.
5. **Icons:** Lucide only, at `iconSize.inline` or `iconSize.toolbar`; an icon-only button has an `aria-label`.
6. **Text:** sentence case; short labels; one term per thing (Jira's terms when in doubt); errors say what to do.
7. **Accessibility:** WCAG 2.2 AA contrast; visible focus; every control has a name that a test or a screen reader
   can find (`getByRole(…, { name })`); color is never the only signal.
8. **Security:** an inline script needs a CSP hash or nonce once a CSP exists.

`CLAUDE.md` gets a line under Coding Conventions pointing to it; `BUILD_PHASES.md` gets a "UI modernization
(GU-163)" section with the six stories.

## 8. Tests

- **Vitest, `src/theme/theme.test.ts`:**
  - every text pair in §2 meets its threshold in both schemes (4.5:1 for text, 3:1 for the accent as a focus ring and for `border.control`, the borders that
    mark a control's edge), computed with `contrast.ts` from the token objects, so a new token is checked by adding it
    to the list;
  - the start-up script rendered by the plugin's function uses the attribute and the storage key in
    `colorSchemeConfig.ts`.
- **e2e, `e2e/theme.spec.ts`** (a new browser context per test, so nothing carries over):
  1. Signed in, the profile menu › Theme › Dark: `<html>` has `data-dark` and the page background is the dark one;
     after a reload it is still dark, before and after the app has loaded (the attribute is checked on
     `domcontentloaded`).
  2. Theme › System with the browser emulating dark (`page.emulateMedia({ colorScheme: 'dark' })`): dark; emulating
     light: light.
  3. Theme › Light: light, and stays after a reload.
- All suites and e2e as today; only the icon imports and the profile menu change in tests.
- **Screenshots for the PR** (both schemes: For you, a project's issues, an issue, Members, Settings, the Session
  page), taken with a throwaway Playwright run and attached to the PR, not committed.

## 9. Task groups and PRs

1. **The theme:** `src/theme/` (tokens, components, theme, contrast, the test), `main.tsx`, the Inter font.
2. **Light, dark and system:** `colorSchemeConfig.ts`, the Vite plugin, `index.html`, the Theme choice in
   `ProfileMenu`, `e2e/theme.spec.ts`. PR 1 = groups 1 and 2, with this spec folder and the mockups.
3. **Icons and literals:** the 21 files, `lucide-react`, `@mui/icons-material` removed, the ESLint rule, the
   literals of §6.
4. **The rules:** `.kiro/steering/ui-design.md`, `CLAUDE.md`, `BUILD_PHASES.md`, the screenshots. PR 2 = groups 3 and 4.
