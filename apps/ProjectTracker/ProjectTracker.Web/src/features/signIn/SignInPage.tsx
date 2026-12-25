import Alert from '@mui/material/Alert';
import AlertTitle from '@mui/material/AlertTitle';
import Button from '@mui/material/Button';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { useQueryClient } from '@tanstack/react-query';
import { useNavigate } from '@tanstack/react-router';
import { useEffect, useRef, useState } from 'react';
import { setRequestScope } from '../../api/requestScope';
import { ErrorPanel } from '../../components/ErrorPanel';
import { landingAction } from '../session/landing';
import { offersSignOut, outcomeMessage } from '../session/outcomeMessages';
import { requestTenantPicker } from '../session/pickerRequest';
import { onSessionChanged, useSession } from '../session/sessionQuery';
import { signInState, type SignInSearch } from '../session/signInState';
import { useHostSignIn } from '../session/useHostSignIn';
import { useSessionActions } from '../session/useSessionActions';
import { useStartSignIn } from '../session/useStartSignIn';
import { CenteredPage } from './CenteredPage';

/**
 * The sign-in page (GU-167, design 4): where every sign-in returns, and the page shown only for what Keycloak cannot
 * show, as Jira's. A sign-in's outcome is handled and the person goes on; `go` starts the sign-in at once; after a
 * sign-out, or opened by its address, it says so and offers the sign-in.
 */
export function SignInPage({ search }: { search: SignInSearch }) {
  const { me } = useSession();
  // Decided once: the address changes below (the outcome and `go` are removed), the page does not
  const [state] = useState(() => signInState(search, me !== null));
  const [outcome] = useState(search);

  switch (state) {
    case 'outcome':
      return outcome.error ? <SignInError outcome={outcome} /> : <Landing outcome={outcome} />;
    case 'go':
      return <StartAtOnce next={outcome.next} system={outcome.system ?? false} />;
    case 'home':
      return <GoHome />;
    case 'signedOut':
      return <SignedOut next={outcome.next} />;
  }
}

/** A sign-in that worked: the session is reloaded, the picker opened when needed, and the person goes on. */
function Landing({ outcome }: { outcome: SignInSearch }) {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const handled = useRef(false);

  useEffect(() => {
    if (handled.current) {
      return;
    }
    handled.current = true; // React's development double render must not navigate twice
    const action = landingAction(outcome);
    void (async () => {
      // A sign-in can be another user: the tab starts from the new session's default (GU-112);
      // returning to a scoped page sets its scope again
      setRequestScope(null);
      await onSessionChanged(queryClient);
      if (action.openPicker) {
        // The dialog is app-wide, so it stays open over the page the person goes on to
        requestTenantPicker();
      }
      await navigate({ href: action.navigateTo ?? '/', replace: true });
    })();
  }, [outcome, navigate, queryClient]);

  return <Waiting text={outcome.alreadyMember ? 'Signed in. You were already a member, so nothing changed.' : 'Signing you in…'} />;
}

/** `go`: straight to Keycloak (or the host's company sign-in), back to `next` afterwards. */
function StartAtOnce({ next, system }: { next: string | undefined; system: boolean }) {
  const navigate = useNavigate();
  const startSignIn = useStartSignIn();
  const started = useRef(false);

  useEffect(() => {
    if (started.current) {
      return;
    }
    started.current = true;
    void (async () => {
      // `go` leaves the address first, so Back from Keycloak does not start another sign-in
      await navigate({ to: '/sign-in', search: next ? { next } : {}, replace: true });
      startSignIn.mutate({ kind: 'login', system });
    })();
  }, [navigate, next, system, startSignIn]);

  if (startSignIn.isError) {
    return <ErrorPanel error={startSignIn.error} title="Could not start the sign-in" />;
  }
  return <Waiting text="Taking you to the sign-in…" />;
}

function GoHome() {
  const navigate = useNavigate();
  useEffect(() => {
    void navigate({ to: '/', replace: true });
  }, [navigate]);
  return <Waiting text="Signed in. Opening Project Tracker…" />;
}

function Waiting({ text }: { text: string }) {
  return (
    <CenteredPage>
      <Typography role="status" color="text.secondary">
        {text}
      </Typography>
    </CenteredPage>
  );
}

/** After a sign-out, or opened by its address. */
function SignedOut({ next }: { next: string | undefined }) {
  const navigate = useNavigate();
  useEffect(() => {
    // Only `next` stays in the address: a sign-in from here returns to it
    void navigate({ to: '/sign-in', search: next ? { next } : {}, replace: true });
  }, [navigate, next]);
  return (
    <CenteredPage>
      <Stack spacing={3}>
        <Typography variant="h5" component="h1">
          You are signed out.
        </Typography>
        <SignInButtons primary="Sign in" other="Sign in with a different account" />
      </Stack>
    </CenteredPage>
  );
}

/** A sign-in that Keycloak or the API refused: its message, and the ways on. It never starts a sign-in by itself. */
function SignInError({ outcome }: { outcome: SignInSearch }) {
  const navigate = useNavigate();
  const { signOutEverywhere } = useSessionActions();
  const code = outcome.error ?? '';
  useEffect(() => {
    // The outcome leaves the address; the message stays (it is kept in state)
    void navigate({ to: '/sign-in', search: outcome.next ? { next: outcome.next } : {}, replace: true });
  }, [navigate, outcome.next]);

  return (
    <CenteredPage>
      <Stack spacing={3}>
        <Typography variant="h5" component="h1">
          The sign-in did not complete
        </Typography>
        <Alert severity="error">
          <AlertTitle>The sign-in did not complete: {code}</AlertTitle>
          {outcomeMessage(code)}
          {outcome.idpError && <> Keycloak's code: {outcome.idpError}.</>}
        </Alert>
        {offersSignOut(code) ? (
          // GU-69 part 2: refused after the company's sign-in let them in: sign out of it, so another account can be used
          <Stack spacing={2}>
            <Button variant="contained" loading={signOutEverywhere.isPending} onClick={() => signOutEverywhere.mutate()}>
              Sign out
            </Button>
            {signOutEverywhere.isError && <ErrorPanel error={signOutEverywhere.error} title="Sign-out failed" />}
          </Stack>
        ) : (
          <SignInButtons primary="Sign in" other="Try a different account" forcePrimary={code === 'REAUTH_REQUIRED'} />
        )}
      </Stack>
    </CenteredPage>
  );
}

interface SignInButtonsProps {
  primary: string;
  other: string;
  /** The primary button asks for the password too (a session too old to use). */
  forcePrimary?: boolean;
}

/**
 * The sign-in buttons. "Ask for my password" (development and the tests) and, on an enterprise organization's host
 * that signs in through the company, "Sign in with a password account" (the first admin's, if the company's fails).
 */
function SignInButtons({ primary, other, forcePrimary = false }: SignInButtonsProps) {
  const startSignIn = useStartSignIn();
  const host = useHostSignIn().data;
  const busy = startSignIn.isPending;

  return (
    <Stack spacing={2}>
      <Button variant="contained" disabled={busy} onClick={() => startSignIn.mutate({ kind: 'login', forceLogin: forcePrimary })}>
        {primary}
      </Button>
      <Button variant="outlined" disabled={busy} onClick={() => startSignIn.mutate({ kind: 'login', forceLogin: true })}>
        {other}
      </Button>
      <Stack spacing={0.5} sx={{ alignItems: 'center' }}>
        <Button size="small" disabled={busy} onClick={() => startSignIn.mutate({ kind: 'login', forceLogin: true })}>
          Sign in and ask for my password
        </Button>
        {host?.companySignIn && (
          <Button size="small" disabled={busy} onClick={() => startSignIn.mutate({ kind: 'login', passwordSignIn: true })}>
            Sign in with a password account
          </Button>
        )}
      </Stack>
      {startSignIn.isError && <ErrorPanel error={startSignIn.error} title="Could not start the sign-in" />}
    </Stack>
  );
}
