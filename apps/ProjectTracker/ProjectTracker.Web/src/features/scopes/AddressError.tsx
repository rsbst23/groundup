import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { Link, type ErrorComponentProps } from '@tanstack/react-router';
import { ApiError } from '../../api/errors';
import { ErrorPanel } from '../../components/ErrorPanel';
import { useStartSignIn } from '../session/useStartSignIn';

/**
 * An address that does not open (GU-117). Signed out: sign in and come back. Not found and not
 * allowed are one message, so an address does not tell whether a private project exists; the same
 * for an organization's page on a host that names none (400).
 */
export function AddressError({ error }: ErrorComponentProps) {
  const apiError = error instanceof ApiError ? error : null;
  if (apiError?.status === 401) {
    return <ErrorPanel error={apiError} title="Sign in to open this page" />;
  }
  if (apiError?.status !== 404 && apiError?.status !== 400) {
    return <ErrorPanel error={error} title="Could not open this page" />;
  }
  return (
    <Paper sx={{ p: 3, maxWidth: 720 }}>
      <Stack spacing={2}>
        <Typography variant="h5">This page does not exist, or you cannot open it</Typography>
        <Alert severity="info">Check the address, or ask an administrator of the organization or project to add you.</Alert>
        <Typography>
          <Link to="/">Go to For you</Link>
        </Typography>
      </Stack>
    </Paper>
  );
}

/**
 * A System page that does not open (GU-117, D16): only System Admins may open System. On any host,
 * including an organization's own one, a System Admin signs in through the shared realm and comes back.
 */
export function SystemAddressError(props: ErrorComponentProps) {
  const startSignIn = useStartSignIn();
  const apiError = props.error instanceof ApiError ? props.error : null;
  if (apiError?.status !== 404 && apiError?.status !== 401) {
    return <AddressError {...props} />;
  }
  return (
    <Paper sx={{ p: 3, maxWidth: 720 }}>
      <Stack spacing={2}>
        <Typography variant="h5">System administration needs a System Admin sign-in</Typography>
        <Alert severity="info">Sign in with a System Admin account. On an organization's own address this uses the shared sign-in, not the organization's.</Alert>
        <Button
          variant="contained"
          sx={{ alignSelf: 'flex-start' }}
          loading={startSignIn.isPending}
          onClick={() => startSignIn.mutate({ kind: 'login', system: true, forceLogin: apiError.status === 404 })}
        >
          Sign in as a System Admin
        </Button>
      </Stack>
    </Paper>
  );
}
