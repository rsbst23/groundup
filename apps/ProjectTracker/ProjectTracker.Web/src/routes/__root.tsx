import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Paper from '@mui/material/Paper';
import Typography from '@mui/material/Typography';
import { createRootRouteWithContext, Link, Outlet, useLocation, type ErrorComponentProps } from '@tanstack/react-router';
import { lazy, Suspense } from 'react';
import { isScopeRefusal } from '../api/errors';
import { ErrorPanel } from '../components/ErrorPanel';
import { ShellLayout } from '../features/shell/ShellLayout';
import { SIGN_IN_PATH } from '../features/session/returnTo';
import { sessionQueryOptions } from '../features/session/sessionQuery';
import type { RouterContext } from '../router';

// Devtools only in development, loaded lazily so the production build does not include them.
const Devtools = import.meta.env.DEV
  ? lazy(async () => {
      const [{ TanStackRouterDevtools }, { ReactQueryDevtools }] = await Promise.all([
        import('@tanstack/react-router-devtools'),
        import('@tanstack/react-query-devtools'),
      ]);
      return {
        default: () => (
          <>
            <TanStackRouterDevtools position="bottom-right" />
            <ReactQueryDevtools buttonPosition="bottom-left" />
          </>
        ),
      };
    })
  : () => null;

export const Route = createRootRouteWithContext<RouterContext>()({
  // Every page renders with the session known (signed out is null, not an error). A scope the tab
  // cannot open is the scope layout's to show (GU-112), not "the API is not reachable".
  loader: ({ context }) =>
    context.queryClient.ensureQueryData(sessionQueryOptions()).catch((error: unknown) => {
      if (isScopeRefusal(error)) {
        return null;
      }
      throw error;
    }),
  component: RootLayout,
  notFoundComponent: NotFound,
  errorComponent: ApiUnavailable,
});

/** Shown when the session cannot be loaded at all, usually because the sample API is not running. */
function ApiUnavailable({ error }: ErrorComponentProps) {
  return (
    <Box sx={{ p: 4, maxWidth: 800 }}>
      <Typography variant="h5" gutterBottom>
        The sample API is not reachable
      </Typography>
      <Typography gutterBottom>
        Start the sample API (F5, or <code>dotnet run --project apps/ProjectTracker/ProjectTracker.Api</code>) on port 5000, then reload
        this page.
      </Typography>
      <Box sx={{ my: 2 }}>
        <ErrorPanel error={error} title="Loading the session failed" />
      </Box>
      <Button variant="contained" onClick={() => window.location.reload()}>
        Reload
      </Button>
    </Box>
  );
}

function RootLayout() {
  const { pathname } = useLocation();
  const devtools = (
    <Suspense fallback={null}>
      <Devtools />
    </Suspense>
  );
  // The sign-in page is a small centered page of its own (GU-167): no top bar, no sidebar
  if (pathname === SIGN_IN_PATH) {
    return (
      <>
        <Outlet />
        {devtools}
      </>
    );
  }
  return (
    <ShellLayout>
      <Outlet />
      {devtools}
    </ShellLayout>
  );
}

function NotFound() {
  return (
    <Paper sx={{ p: 3 }}>
      <Typography variant="h5" gutterBottom>
        Page not found
      </Typography>
      <Typography>
        There is no page at this address. <Link to="/">Go to For you</Link>.
      </Typography>
    </Paper>
  );
}
