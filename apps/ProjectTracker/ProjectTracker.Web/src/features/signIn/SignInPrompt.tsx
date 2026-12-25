import Button from '@mui/material/Button';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { ErrorPanel } from '../../components/ErrorPanel';
import { useStartSignIn } from '../session/useStartSignIn';

/**
 * A page part that needs a session, shown signed out (GU-167, G3): one sentence and Sign in, which comes back here.
 * Rare now: the pages that need a session send a signed-out person to the sign-in before they open.
 */
export function SignInPrompt() {
  const startSignIn = useStartSignIn();
  return (
    <Paper sx={{ p: 3 }}>
      <Stack spacing={2} sx={{ alignItems: 'flex-start' }}>
        <Typography>Sign in to see this page.</Typography>
        <Button variant="contained" loading={startSignIn.isPending} onClick={() => startSignIn.mutate({ kind: 'login' })}>
          Sign in
        </Button>
        {startSignIn.isError && <ErrorPanel error={startSignIn.error} title="Could not start the sign-in" />}
      </Stack>
    </Paper>
  );
}
