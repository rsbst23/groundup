import InitColorSchemeScript from '@mui/material/InitColorSchemeScript';
import { createElement } from 'react';
import { renderToStaticMarkup } from 'react-dom/server';
import { colorSchemeConfig } from './colorSchemeConfig';

/**
 * MUI's color-scheme start-up script as HTML (GU-164, design §4), for the top of `index.html`'s `<head>`. It reads
 * the stored choice and marks `<html>` before anything paints, so a reload never flashes the other scheme. In a
 * single-page app the component itself would render too late, so it is rendered here once, by the Vite plugin.
 */
export function colorSchemeScriptHtml(): string {
  return renderToStaticMarkup(
    createElement(InitColorSchemeScript, {
      attribute: colorSchemeConfig.attribute,
      modeStorageKey: colorSchemeConfig.modeStorageKey,
      colorSchemeStorageKey: colorSchemeConfig.colorSchemeStorageKey,
      defaultMode: colorSchemeConfig.defaultMode,
    }),
  );
}
