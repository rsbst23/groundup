/**
 * How the color scheme is chosen and remembered (GU-164, design §4), shared by the theme, its provider and the
 * start-up script in `index.html`, so the three cannot drift apart. Plain values: `vite.config.ts` reads them too.
 */
export const colorSchemeConfig = {
  /** `<html data-light>` or `<html data-dark>`: the theme's `colorSchemeSelector` and the script's `attribute`. */
  attribute: 'data',
  /** Where the person's choice (`light`, `dark` or `system`) is kept in local storage. */
  modeStorageKey: 'mui-mode',
  /** Where the scheme last applied for each mode is kept. */
  colorSchemeStorageKey: 'mui-color-scheme',
  /** Before anyone chooses: follow the operating system. */
  defaultMode: 'system',
} as const;

/** The choices people have, in the order the menu shows them. */
export const themeModes = [
  { mode: 'light', label: 'Light' },
  { mode: 'dark', label: 'Dark' },
  { mode: 'system', label: 'System' },
] as const;

export type ThemeMode = (typeof themeModes)[number]['mode'];
