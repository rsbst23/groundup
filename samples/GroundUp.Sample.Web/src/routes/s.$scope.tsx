import Alert from '@mui/material/Alert';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { createFileRoute, Link, Outlet, redirect, type ErrorComponentProps } from '@tanstack/react-router';
import { INVALID_SCOPE, REAUTH_REQUIRED, isScopeRefusal } from '../api/errors';
import { getRequestScope, isScopeKey, setRequestScope } from '../api/requestScope';
import { ErrorPanel } from '../components/ErrorPanel';
import { resetNonSessionQueries, sessionQueryOptions } from '../features/session/sessionQuery';

/**
 * Every page that works in a scope lives under `/s/{levelKey}:{scopeId}/` (GU-112). Opening one makes
 * it the tab's scope: apiFetch sends it as `X-GroundUp-Scope`, so another tab can work somewhere else
 * with the same sign-in. When the tab moves to another scope, everything loaded for the old one is
 * cleared (as a tenant switch does), then the session is loaded for the new one, which also checks
 * that the user may open it.
 */
export const Route = createFileRoute('/s/$scope')({
  beforeLoad: async ({ params, context, preload }) => {
    if (!isScopeKey(params.scope)) {
      throw redirect({ to: '/' });
    }
    // Hovering a link preloads it: that must not move the tab
    if (preload) {
      return;
    }
    if (getRequestScope() !== params.scope) {
      setRequestScope(params.scope);
      await resetNonSessionQueries(context.queryClient);
    }
    try {
      await context.queryClient.ensureQueryData(sessionQueryOptions(params.scope));
    } catch (error) {
      // Back to the token's default, so the app around the message (and its links) still works
      setRequestScope(null);
      throw error;
    }
  },
  component: Outlet,
  errorComponent: ScopeError,
});

/** "You can't open this": the scope does not exist, the user may not open it, or it needs another sign-in. */
function ScopeError({ error }: ErrorComponentProps) {
  if (!isScopeRefusal(error)) {
    return <ErrorPanel error={error} title="Could not open this page" />;
  }
  return (
    <Paper sx={{ p: 3, maxWidth: 720 }}>
      <Stack spacing={2}>
        <Typography variant="h5">You can't open this</Typography>
        {error.errorCode === REAUTH_REQUIRED ? (
          <ErrorPanel error={error} title="This organization needs you to sign in again" />
        ) : (
          <Alert severity="info">
            {error.errorCode === INVALID_SCOPE
              ? 'This address does not name a scope.'
              : 'It does not exist, or you are not a member of it. Ask an administrator there to add you.'}
          </Alert>
        )}
        <Typography>
          <Link to="/">Go to your default scope</Link>
        </Typography>
      </Stack>
    </Paper>
  );
}
