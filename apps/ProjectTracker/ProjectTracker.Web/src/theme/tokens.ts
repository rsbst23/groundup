/**
 * Option A's values (GU-164, `.kiro/specs/ui-modernization/gu-164-foundation/design.md` §2): the only place colors,
 * type, radius, shadows and icon sizes are written. Components use them through the theme (`theme.vars`, palette
 * keys in `sx`, typography variants), never as literals. A new color goes here for both schemes, and into the
 * contrast pairs of `theme.test.ts`.
 */

/** One color scheme's palette, in the shape MUI's `colorSchemes.{light,dark}.palette` takes. */
export interface SchemePalette {
  background: { default: string; paper: string; subtle: string; sidebar: string };
  text: { primary: string; secondary: string; disabled: string };
  divider: string;
  border: { control: string };
  primary: { main: string; contrastText: string; soft: string; onSoft: string };
  /** System administration's band (GU-166): an amber, so it is never taken for an organization's settings. */
  system: { soft: string; onSoft: string };
  /** A starred project's filled star (GU-122): an amber, as Jira's; an icon, so 3:1 on every surface. */
  star: { main: string };
  error: { main: string };
  warning: { main: string };
  success: { main: string };
  info: { main: string };
  action: { hover: string; selected: string };
}

export const lightPalette: SchemePalette = {
  background: { default: '#ffffff', paper: '#ffffff', subtle: '#fafafa', sidebar: '#f7f7f8' },
  text: { primary: '#18181b', secondary: '#63636b', disabled: '#a1a1aa' },
  divider: '#e7e7ea',
  border: { control: '#8a8a93' },
  primary: { main: '#5a66cf', contrastText: '#ffffff', soft: '#eef0fb', onSoft: '#4b55c4' },
  system: { soft: '#fdf1dc', onSoft: '#8a4a06' },
  star: { main: '#b7791f' },
  error: { main: '#d92d20' },
  warning: { main: '#b54708' },
  success: { main: '#067647' },
  info: { main: '#2f4fc7' },
  action: { hover: 'rgba(24, 24, 27, 0.04)', selected: 'rgba(24, 24, 27, 0.07)' },
};

export const darkPalette: SchemePalette = {
  background: { default: '#101012', paper: '#161618', subtle: '#1a1a1d', sidebar: '#141416' },
  text: { primary: '#ededf0', secondary: '#a1a1aa', disabled: '#5c5c64' },
  divider: '#2a2a2f',
  border: { control: '#6b6b74' },
  primary: { main: '#8b93ec', contrastText: '#0f1024', soft: '#22243a', onSoft: '#8b93ec' },
  system: { soft: '#2e2412', onSoft: '#f4b857' },
  star: { main: '#f4b857' },
  error: { main: '#f97066' },
  warning: { main: '#fdb022' },
  success: { main: '#47cd89' },
  info: { main: '#84a9ff' },
  action: { hover: 'rgba(237, 237, 240, 0.06)', selected: 'rgba(237, 237, 240, 0.10)' },
};

/** Tooltips: dark on light pages, light on dark ones. */
export const tooltip = {
  light: { background: '#18181b', text: '#ffffff' },
  dark: { background: '#ededf0', text: '#18181b' },
} as const;

export const fontFamily = "'Inter Variable', system-ui, 'Segoe UI', sans-serif";
export const fontFamilyMono = "ui-monospace, 'Cascadia Code', Consolas, monospace";

/** The type scale (design §2; D7: 14px body text, as Jira's). Sizes in px, as [size, line height, weight]. */
export const typeScale = {
  h1: [32, 40, 600],
  h2: [28, 36, 600],
  h3: [24, 32, 600],
  h4: [24, 32, 600],
  h5: [20, 28, 600],
  h6: [16, 24, 600],
  subtitle1: [14, 20, 600],
  subtitle2: [13, 18, 600],
  body1: [14, 20, 400],
  body2: [13, 18, 400],
  caption: [12, 16, 400],
  overline: [11, 16, 600],
  button: [14, 20, 500],
} as const;

/** Corner radius: controls, and the larger surfaces (cards, menus, dialogs). */
export const radius = { control: 6, surface: 8 } as const;

/** Control heights in px. */
export const controlHeight = { small: 28, medium: 32, large: 40 } as const;

/** Shadows in the light scheme; in the dark one, surfaces use a border instead. */
export const shadow = {
  card: '0 1px 2px rgba(16, 16, 20, 0.05)',
  raised: '0 1px 3px rgba(16, 16, 20, 0.08)',
  menu: '0 12px 32px rgba(16, 16, 20, 0.14)',
} as const;

/**
 * Avatars' colors (GU-165): an organization's or project's initial in a square, a person's initials in a circle. White
 * text on each passes 4.5:1, so the same colors serve both schemes. A scope's color is chosen by its id (stable).
 */
export const identityColors = ['#4f46e5', '#1d4ed8', '#0369a1', '#0f766e', '#15803d', '#b45309', '#be123c', '#7c3aed'] as const;

/** System's avatar: neutral, so it never looks like an organization. */
export const systemIdentityColor = '#52525b';

/** The text on an avatar. */
export const identityText = '#ffffff';

/** Icon sizes (Lucide, 2px stroke): in text, buttons and menus; in the top bar's icon buttons. */
export const iconSize = { inline: 16, toolbar: 18 } as const;
