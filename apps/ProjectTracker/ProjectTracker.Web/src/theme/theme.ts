import { createTheme, type Shadows } from '@mui/material/styles';
import { colorSchemeConfig } from './colorSchemeConfig';
import { components } from './components';
import { darkPalette, fontFamily, fontFamilyMono, lightPalette, radius, shadow, typeScale } from './tokens';

// The keys option A adds to MUI's palette and typography (design §2), typed for `sx` and `theme.vars`
declare module '@mui/material/styles' {
  interface CssThemeVariables {
    enabled: true;
  }
  interface TypeBackground {
    subtle: string;
    sidebar: string;
  }
  interface PaletteColor {
    soft?: string;
    onSoft?: string;
  }
  interface SimplePaletteColorOptions {
    soft?: string;
    onSoft?: string;
  }
  interface Palette {
    border: { control: string };
    system: { soft: string; onSoft: string };
    star: { main: string };
  }
  interface PaletteOptions {
    border?: { control: string };
    system?: { soft: string; onSoft: string };
    star?: { main: string };
  }
  interface TypographyVariants {
    fontFamilyMono: string;
  }
  interface TypographyVariantsOptions {
    fontFamilyMono?: string;
  }
}

const rem = (px: number) => `${px / 16}rem`;

/** A typography variant from the scale: size and line height in rem, so the browser's text size still applies. */
function variant([size, line, weight]: readonly [number, number, number]) {
  return { fontSize: rem(size), lineHeight: line / size, fontWeight: weight };
}

/** MUI wants 25 shadows; the light scheme's three, held for the levels in between. */
const shadows = Array.from({ length: 25 }, (_, level) =>
  level === 0 ? 'none' : level === 1 ? shadow.card : level < 8 ? shadow.raised : shadow.menu,
) as Shadows;

/**
 * Project Tracker's theme (GU-164): option A, Clean, in a light and a dark color scheme, switched by an attribute on
 * `<html>` (`data-light` or `data-dark`) and written as CSS variables, so one style serves both schemes.
 */
export const theme = createTheme({
  cssVariables: { colorSchemeSelector: colorSchemeConfig.attribute },
  colorSchemes: {
    light: { palette: lightPalette },
    dark: { palette: darkPalette },
  },
  typography: {
    fontFamily,
    fontFamilyMono,
    h1: variant(typeScale.h1),
    h2: variant(typeScale.h2),
    h3: variant(typeScale.h3),
    h4: variant(typeScale.h4),
    h5: variant(typeScale.h5),
    h6: variant(typeScale.h6),
    subtitle1: variant(typeScale.subtitle1),
    subtitle2: variant(typeScale.subtitle2),
    body1: variant(typeScale.body1),
    body2: variant(typeScale.body2),
    caption: variant(typeScale.caption),
    overline: { ...variant(typeScale.overline), textTransform: 'uppercase', letterSpacing: '0.04em' },
    button: { ...variant(typeScale.button), textTransform: 'none' },
  },
  shape: { borderRadius: radius.control },
  shadows,
  components,
});
