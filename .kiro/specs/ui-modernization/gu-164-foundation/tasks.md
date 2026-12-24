# Tasks: UI foundation (GU-164)

Requirements and design approved (2026-12-23, with D7: 14px body text). One numbered task at a time, then stop for
Rob's review. Branch: `ui/gu-163-mockups` (it already holds this spec and the mockups, which go with PR 1).

**Gap analysis (applied below):**
- The start-up script is built by a function in `src/theme/colorSchemeScript.ts` (it renders MUI's
  `InitColorSchemeScript` with `react-dom/server`), so `vite.config.ts` and the Vitest test use the same code.
  `vite.config.ts` already imports from `src/` (`proxiedPrefixes.ts`).
- Vitest runs `src/**/*.test.ts` in Node with no DOM: the theme test reads the token objects and the script's markup,
  and renders no component.
- New packages are pinned to exact versions, as the others in `package.json` are.
- The e2e helpers open the profile menu by `getByRole('banner').getByRole('button', { name: 'Profile' })`; the Theme
  items are added to that menu, so nothing else in the helpers changes.
- The e2e test that clicks `getByTestId('CancelIcon')` uses the icon MUI's `Chip` draws itself, which stays.
- Buttons in sentence case change how they look, not their accessible names, so `getByRole(…, { name })` and the
  demo scripts keep working.
- Keycloak's own pages are not themed here (GU-167).

## PR 1: the theme, light and dark

- [x] 1. The theme
  - [x] 1.1 `src/theme/tokens.ts`: both palettes with the new keys (`background.subtle`, `background.sidebar`,
        `primary.soft`, `primary.onSoft`, `border.control`), the type scale, `fontFamilyMono`, radius, shadows,
        `iconSize` (design §2)
  - [x] 1.2 `src/theme/theme.ts`: `createTheme` with `cssVariables: { colorSchemeSelector: 'data' }` and both color
        schemes; the type augmentations; `src/theme.ts` removed and `main.tsx` importing the new one
  - [x] 1.3 `src/theme/components.ts`: the component styles of design §3, dark differences through
        `theme.applyStyles('dark', …)`
  - [x] 1.4 Inter: `@fontsource-variable/inter` added and imported in `main.tsx`; `@fontsource/roboto` removed
  - [x] 1.5 `src/theme/contrast.ts` and `src/theme/theme.test.ts`: every pair of design §2 in both schemes
  - [x] 1.6 `tsc`, `eslint`, Vitest green; the app looked at in light (the dark scheme is reachable in task 2)
  - **Stop: Rob reviews task 1.**
- [x] 2. Light, dark and system
  - [x] 2.1 `src/theme/colorSchemeConfig.ts` (attribute, storage keys, default mode) used by the theme provider and
        the script
  - [x] 2.2 `src/theme/colorSchemeScript.ts` and the `colorSchemeScript()` Vite plugin (the script right after
        `<meta charset>`, dev and build); `<meta name="color-scheme" content="light dark">` in `index.html`
  - [x] 2.3 `main.tsx`: `ThemeProvider` with `defaultMode` and `disableTransitionOnChange`; `CssBaseline
        enableColorScheme`
  - [x] 2.4 `ProfileMenu`: the Theme section (Light, Dark, System as `menuitemradio`, a check on the current one,
        System while the mode is unknown)
  - [x] 2.5 Vitest: the script's attribute and storage key match `colorSchemeConfig.ts`
  - [x] 2.6 `e2e/theme.spec.ts`: Dark and a reload (the attribute already set at `domcontentloaded`); System
        following the emulated scheme; Light kept after a reload
  - [x] 2.7 All suites green (GroundUp unit and integration, Project Tracker unit and integration, Vitest, e2e,
        `tsc`, `eslint`)
  - **Stop: Rob reviews task 2. Open PR 1** (the spec folder, the mockups, tasks 1 and 2).

## PR 2: icons, literals and the rules

- [x] 3. Icons and literals
  - [x] 3.1 `lucide-react` added; the 16 icons in 21 files (and the Theme check mark) replaced as in design §5, at `iconSize` sizes;
        `@mui/icons-material` removed
  - [x] 3.2 `eslint.config.js`: `no-restricted-imports` for `@mui/icons-material`
  - [x] 3.3 The literals of design §6: the three code blocks, `SettingPage`'s title, the five `monospace` fonts
  - [x] 3.4 `tsc`, `eslint`, Vitest, e2e green
  - **Stop: Rob reviews task 3.**
- [x] 4. The rules
  - [x] 4.1 `.kiro/steering/ui-design.md` (design §7), always included
  - [x] 4.2 `CLAUDE.md`: a line pointing to it; `BUILD_PHASES.md`: the UI modernization section (GU-163, its six
        stories)
  - [x] 4.3 Screenshots of For you, a project's issues, an issue, Members, Settings and the Session page in both
        schemes, for the PR (not committed)
  - [x] 4.4 All suites green
  - **Stop: Rob reviews task 4. Open PR 2.**
