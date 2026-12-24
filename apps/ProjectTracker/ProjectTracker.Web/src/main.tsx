import '@fontsource-variable/inter';

import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { QueryClientProvider } from '@tanstack/react-query';
import { RouterProvider } from '@tanstack/react-router';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { queryClient } from './queryClient';
import { router } from './router';
import { colorSchemeConfig } from './theme/colorSchemeConfig';
import { theme } from './theme/theme';

const rootElement = document.getElementById('root');
if (!rootElement) {
  throw new Error('The #root element is missing from index.html.');
}

createRoot(rootElement).render(
  <StrictMode>
    <ThemeProvider
      theme={theme}
      defaultMode={colorSchemeConfig.defaultMode}
      modeStorageKey={colorSchemeConfig.modeStorageKey}
      colorSchemeStorageKey={colorSchemeConfig.colorSchemeStorageKey}
      disableTransitionOnChange
    >
      <CssBaseline enableColorScheme />
      <QueryClientProvider client={queryClient}>
        <RouterProvider router={router} />
      </QueryClientProvider>
    </ThemeProvider>
  </StrictMode>,
);
