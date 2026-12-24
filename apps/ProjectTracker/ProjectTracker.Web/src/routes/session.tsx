import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { useQueryClient } from '@tanstack/react-query';
import { createFileRoute, useNavigate } from '@tanstack/react-router';
import { useEffect, useRef, useState } from 'react';
import { setRequestScope } from '../api/requestScope';
import { CreateEnterprisePanel } from '../features/enterprise/CreateEnterprisePanel';
import { CallbackOutcome } from '../features/session/components/CallbackOutcome';
import { CreateOrganizationForm } from '../features/session/components/CreateOrganizationForm';
import { OrganizationsPanel } from '../features/session/components/OrganizationsPanel';
import { ProfileDetails } from '../features/session/components/ProfileDetails';
import { SignedOutPanel } from '../features/session/components/SignedOutPanel';
import { SignOutPanel } from '../features/session/components/SignOutPanel';
import { landingAction } from '../features/session/landing';
import { requestTenantPicker } from '../features/session/pickerRequest';
import { onSessionChanged, useSession } from '../features/session/sessionQuery';
import { isCallbackLanding, sessionSearchSchema } from '../features/session/sessionSearch';

/**
 * The Session page: Personal settings › Profile (GU-166) when signed in, in the settings layout; also where a sign-in
 * lands, with the person's organizations and Create an organization until GU-167 gives them their own step.
 */
export const Route = createFileRoute('/session')({
  validateSearch: sessionSearchSchema,
  component: SessionPage,
});

function SessionPage() {
  const search = Route.useSearch();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { me, tenants, tenantsLoading, isLoading } = useSession();

  // The outcome is kept in state, so the message stays after it is removed from the address
  const [outcome] = useState(search);
  const handled = useRef(false);

  useEffect(() => {
    if (handled.current || !isCallbackLanding(outcome)) {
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
        // The dialog is app-wide, so it stays open over the page the user returns to
        requestTenantPicker();
      }
      if (action.navigateTo) {
        await navigate({ href: action.navigateTo, replace: true });
      } else {
        await navigate({ to: '/session', search: {}, replace: true });
      }
    })();
  }, [outcome, navigate, queryClient]);

  if (isLoading) {
    return <Typography color="text.secondary">Loading the session…</Typography>;
  }

  const choosing = me !== null && me.tenantId === null && tenants.length > 0;
  const organizations = me && (
    <OrganizationsPanel tenants={tenants} currentTenantId={me.tenantId} choosing={choosing} loading={tenantsLoading} />
  );

  return (
    <Stack spacing={2}>
      {isCallbackLanding(outcome) && <CallbackOutcome outcome={outcome} />}
      {!me ? (
        <SignedOutPanel />
      ) : (
        <>
          {choosing && organizations}
          <ProfileDetails me={me} />
          {!choosing && organizations}
          <CreateOrganizationForm />
          <CreateEnterprisePanel isSystemAdmin={me.isSystemAdmin ?? false} />
          <SignOutPanel />
        </>
      )}
    </Stack>
  );
}
