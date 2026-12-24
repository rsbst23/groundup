import js from '@eslint/js';
import pluginQuery from '@tanstack/eslint-plugin-query';
import reactHooks from 'eslint-plugin-react-hooks';
import reactRefresh from 'eslint-plugin-react-refresh';
import globals from 'globals';
import tseslint from 'typescript-eslint';

export default tseslint.config(
  { ignores: ['dist', 'src/routeTree.gen.ts'] },
  {
    extends: [js.configs.recommended, ...tseslint.configs.recommended, ...pluginQuery.configs['flat/recommended']],
    files: ['**/*.{ts,tsx}'],
    languageOptions: {
      ecmaVersion: 2022,
      globals: globals.browser,
    },
    plugins: {
      'react-hooks': reactHooks,
      'react-refresh': reactRefresh,
    },
    rules: {
      ...reactHooks.configs.recommended.rules,
      // Route files export a Route object alongside the component, which is how TanStack Router works.
      'react-refresh/only-export-components': ['warn', { allowConstantExport: true }],
      // GU-164: Lucide is the icon set (.kiro/steering/ui-design.md)
      'no-restricted-imports': [
        'error',
        { patterns: [{ group: ['@mui/icons-material', '@mui/icons-material/*'], message: 'Use lucide-react icons (iconSize from src/theme/tokens).' }] },
      ],
    },
  },
  {
    // Route files export a Route object and keep their page component private; the router
    // plugin's code splitting handles hot reload for them.
    files: ['src/routes/**/*.tsx'],
    rules: { 'react-refresh/only-export-components': 'off' },
  },
  {
    files: ['vite.config.ts', 'src/**/*.test.ts', 'demo/**/*.ts'],
    languageOptions: { globals: globals.node },
  },
);
