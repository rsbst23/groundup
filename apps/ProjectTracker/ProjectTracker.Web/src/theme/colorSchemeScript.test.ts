import { describe, expect, it } from 'vitest';
import { colorSchemeConfig, themeModes } from './colorSchemeConfig';
import { colorSchemeScriptHtml } from './colorSchemeScript';
import { theme } from './theme';

describe('the color-scheme start-up script', () => {
  const html = colorSchemeScriptHtml();

  it('colorSchemeScriptHtml_Always_IsOneInlineScript', () => {
    expect(html).toMatch(/^<script[^>]*>[\s\S]+<\/script>$/);
    expect(html.match(/<script/g)).toHaveLength(1);
  });

  it('colorSchemeScriptHtml_Always_ReadsTheStorageKeysOfTheConfig', () => {
    expect(html).toContain(colorSchemeConfig.modeStorageKey);
    expect(html).toContain(colorSchemeConfig.colorSchemeStorageKey);
  });

  it('colorSchemeScriptHtml_Always_DefaultsToSystem', () => {
    expect(html).toContain(`"${colorSchemeConfig.defaultMode}"`);
  });

  it('colorSchemeScriptHtml_Always_MarksTheDataAttributeTheThemeSelects', () => {
    // 'data' marks <html data-dark> or <html data-light>, and the theme's variables are under that selector
    expect(html).toContain('data-');
    expect(theme.colorSchemeSelector).toBe(colorSchemeConfig.attribute);
  });
});

describe('the theme choices', () => {
  it('themeModes_Always_LightDarkAndSystemInThatOrder', () => {
    expect(themeModes.map((choice) => choice.label)).toEqual(['Light', 'Dark', 'System']);
  });
});
