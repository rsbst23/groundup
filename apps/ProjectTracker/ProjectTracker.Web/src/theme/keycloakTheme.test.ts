import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import { contrast } from './contrast';
import { darkPalette, lightPalette, radius } from './tokens';

/**
 * Keycloak's login theme (GU-167, design 2.4): its stylesheet copies option A's colors into PatternFly's custom
 * properties, each line naming its token. This checks that every copied value still equals its token, and that the
 * pairs Keycloak's pages draw pass WCAG AA in both schemes.
 */
const here = dirname(fileURLToPath(import.meta.url));
const css = readFileSync(join(here, '../../../keycloak/themes/project-tracker/login/resources/css/project-tracker.css'), 'utf8');

/** The `--name: value; /* token *\/` lines of one block (`:root` or `.pf-v5-theme-dark`). */
function block(selector: string): Map<string, { value: string; token: string }> {
  const start = css.indexOf(`${selector} {`);
  expect(start, `the ${selector} block`).toBeGreaterThanOrEqual(0);
  const body = css.slice(start, css.indexOf('}', start));
  const lines = new Map<string, { value: string; token: string }>();
  for (const match of body.matchAll(/(--[\w-]+):\s*([^;]+);\s*\/\*\s*([\w.]+)\s*\*\//g)) {
    lines.set(match[1]!, { value: match[2]!.trim(), token: match[3]! });
  }
  return lines;
}

/** A token's value by its dotted name: `light.primary.main`, `radius.control`. */
function token(name: string): string {
  const [first, ...rest] = name.split('.');
  const palettes: Record<string, unknown> = { light: lightPalette, dark: darkPalette };
  if (first === 'radius') {
    return `${radius[rest[0] as keyof typeof radius]}px`;
  }
  let value: unknown = palettes[first!];
  for (const key of rest) {
    value = (value as Record<string, unknown>)[key];
  }
  return String(value);
}

const light = block(':root');
const dark = block('.pf-v5-theme-dark');

describe("Keycloak's login theme (GU-167)", () => {
  it.each([...light, ...dark].map(([name, { value, token: t }]) => [name, t, value] as const))('%s is %s', (_name, t, value) => {
    expect(value.toLowerCase()).toBe(token(t).toLowerCase());
  });

  it('sets the same colors in light and dark', () => {
    const colors = (lines: Map<string, unknown>) => [...lines.keys()].filter((k) => !k.includes('Radius') && !k.startsWith('--pt-radius'));
    expect(colors(dark).sort()).toEqual(colors(light).sort());
  });

  const pairs = (lines: Map<string, { value: string }>): [string, string, string, number][] => {
    const v = (name: string) => lines.get(name)!.value;
    return [
      ['text on the card', v('--pf-v5-global--Color--100'), v('--pf-v5-global--BackgroundColor--100'), 4.5],
      ['secondary text on the card', v('--pf-v5-global--Color--200'), v('--pf-v5-global--BackgroundColor--100'), 4.5],
      ['text on the page', v('--pf-v5-global--Color--100'), v('--pf-v5-global--BackgroundColor--200'), 4.5],
      ['the name above the card', v('--pt-header-color'), v('--pf-v5-global--BackgroundColor--200'), 4.5],
      ['text in a field', v('--pf-v5-global--Color--100'), v('--pt-field-background'), 4.5],
      ['a field edge on its own background', v('--pf-v5-global--BorderColor--200'), v('--pt-field-background'), 3],
      ['a link on the card', v('--pf-v5-global--link--Color'), v('--pf-v5-global--BackgroundColor--100'), 4.5],
      ['the primary button', v('--pt-on-primary'), v('--pf-v5-global--primary-color--100'), 4.5],
      ['a field edge on the card', v('--pf-v5-global--BorderColor--200'), v('--pf-v5-global--BackgroundColor--100'), 3],
      ['an error on the card', v('--pf-v5-global--danger-color--100'), v('--pf-v5-global--BackgroundColor--100'), 4.5],
    ];
  };

  it.each([
    ...pairs(light).map((p) => ['light', ...p] as const),
    ...pairs(dark).map((p) => ['dark', ...p] as const),
  ])('%s: %s meets AA', (_scheme, _name, foreground, background, needs) => {
    expect(contrast(foreground, background)).toBeGreaterThanOrEqual(needs);
  });
});
