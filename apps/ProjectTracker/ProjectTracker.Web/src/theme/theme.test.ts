import { describe, expect, it } from 'vitest';
import { contrast } from './contrast';
import { darkPalette, identityColors, identityText, lightPalette, systemIdentityColor, tooltip, type SchemePalette } from './tokens';

/** WCAG 2.2 AA: text 4.5:1; a control's edge and a focus ring 3:1. */
const TEXT = 4.5;
const EDGE = 3;

/** What sits on what, and how much contrast it needs (design §2). A new color is checked by adding its pair here. */
function pairs(p: SchemePalette): [string, string, string, number][] {
  const surfaces = { page: p.background.default, paper: p.background.paper, subtle: p.background.subtle, sidebar: p.background.sidebar };
  const onEverySurface = (name: string, color: string, needs: number) =>
    Object.entries(surfaces).map(([surface, background]) => [`${name} on ${surface}`, color, background, needs] as [string, string, string, number]);
  return [
    ...onEverySurface('text.primary', p.text.primary, TEXT),
    ...onEverySurface('text.secondary', p.text.secondary, TEXT),
    ...onEverySurface('primary.main (links, the focus ring)', p.primary.main, TEXT),
    ...onEverySurface('border.control', p.border.control, EDGE),
    ...onEverySurface('star.main (a filled star, GU-122)', p.star.main, EDGE),
    ['star.main on primary.soft (a starred project selected in the sidebar)', p.star.main, p.primary.soft, EDGE],
    ['primary.contrastText on primary.main', p.primary.contrastText, p.primary.main, TEXT],
    ['primary.onSoft on primary.soft', p.primary.onSoft, p.primary.soft, TEXT],
    ['system.onSoft on system.soft (the System administration band)', p.system.onSoft, p.system.soft, TEXT],
    ['text.primary on primary.soft (a selected row)', p.text.primary, p.primary.soft, TEXT],
    ['error.main on paper', p.error.main, p.background.paper, TEXT],
    ['warning.main on paper', p.warning.main, p.background.paper, TEXT],
    ['success.main on paper', p.success.main, p.background.paper, TEXT],
    ['info.main on paper', p.info.main, p.background.paper, TEXT],
  ];
}

describe.each([
  ['light', lightPalette],
  ['dark', darkPalette],
] as const)('the %s scheme', (_scheme, palette) => {
  it.each(pairs(palette))('%s meets AA', (_name, foreground, background, needs) => {
    expect(contrast(foreground, background)).toBeGreaterThanOrEqual(needs);
  });
});

describe('tooltips', () => {
  it.each([
    ['light', tooltip.light],
    ['dark', tooltip.dark],
  ] as const)('the %s tooltip text meets AA', (_scheme, colors) => {
    expect(contrast(colors.text, colors.background)).toBeGreaterThanOrEqual(TEXT);
  });
});

describe('avatars', () => {
  it.each([...identityColors, systemIdentityColor])('the avatar text on %s meets AA', (background) => {
    expect(contrast(identityText, background)).toBeGreaterThanOrEqual(TEXT);
  });
});

describe('contrast', () => {
  it('contrast_BlackOnWhite_Is21', () => {
    expect(contrast('#000000', '#ffffff')).toBeCloseTo(21, 5);
  });

  it('contrast_SameColor_Is1', () => {
    expect(contrast('#5e6ad2', '#5e6ad2')).toBeCloseTo(1, 5);
  });

  it('contrast_NotAHexColor_Throws', () => {
    expect(() => contrast('rgba(0,0,0,1)', '#ffffff')).toThrow(/#rrggbb/);
  });
});
