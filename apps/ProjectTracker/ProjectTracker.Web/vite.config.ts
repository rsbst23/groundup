/// <reference types="vitest/config" />
import { tanstackRouter } from '@tanstack/router-plugin/vite';
import react from '@vitejs/plugin-react';
import { defineConfig, loadEnv, type Plugin } from 'vite';
import { proxiedPrefixes } from './src/proxiedPrefixes.ts';
import { colorSchemeScriptHtml } from './src/theme/colorSchemeScript.ts';

/**
 * Puts MUI's color-scheme start-up script first in index.html's <head> (GU-164), in dev and in the build, so the
 * stored light or dark choice applies before the first paint.
 */
function colorSchemeScript(): Plugin {
  const script = colorSchemeScriptHtml();
  // Right after the charset, which browsers want in the page's first 1024 bytes
  const charset = '<meta charset="UTF-8" />';
  return {
    name: 'color-scheme-script',
    transformIndexHtml: {
      order: 'pre',
      handler: (html) => {
        if (!html.includes(charset)) {
          throw new Error(`index.html has no ${charset}: the color-scheme script goes right after it.`);
        }
        return html.replace(charset, `${charset}\n    ${script}`);
      },
    },
  };
}

// The browser only talks to this dev server. API paths are proxied to the sample API with the
// browser's Host kept (changeOrigin: false), so the API builds the Keycloak redirect_uri and the
// post-logout URI on this origin and sets its cookies here, as for a deployed client.
export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), '');
  const target = env.GROUNDUP_API_URL || 'http://localhost:5000';

  return {
    plugins: [
      // Test files can sit next to routes; they are not routes.
      tanstackRouter({ target: 'react', autoCodeSplitting: true, routeFileIgnorePattern: '\\.test\\.ts$' }),
      react(),
      colorSchemeScript(),
    ],
    server: {
      port: 5173,
      // A busy port must fail: Keycloak only accepts the registered redirect URI.
      strictPort: true,
      // An organization's own host (GU-117): acme.localhost needs no hosts file; acme.projecttracker.test does.
      allowedHosts: ['localhost', '.localhost', '.projecttracker.test'],
      // Each key is anchored to a whole segment ("^/api(/|?|end)"), so an organization whose slug starts with
      // one (/healthcare/for-you) stays a page; a plain key would match it as a prefix.
      proxy: Object.fromEntries(
        proxiedPrefixes.map((prefix) => [`^${prefix}(?:[/?]|$)`, { target, changeOrigin: false, xfwd: true }]),
      ),
    },
    build: {
      // MUI and React make the main chunk about 550 kB minified (175 kB gzipped). Fine for a
      // development app; revisit if this becomes a deployed template.
      chunkSizeWarningLimit: 800,
    },
    test: {
      environment: 'node',
      include: ['src/**/*.test.ts'],
    },
  };
});
