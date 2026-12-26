import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { createFileRoute } from '@tanstack/react-router';
import { OrganizationsPanel } from '../features/session/components/OrganizationsPanel';
import { ProfileDetails } from '../features/session/components/ProfileDetails';
import { SignOutPanel } from '../features/session/components/SignOutPanel';
import { useSession } from '../features/session/sessionQuery';
import { requireSession } from '../routing/requireSession';

/**
 * Profile and sessions (GU-166 Personal settings › Profile; GU-167, design 8), in the settings layout: the profile,
 * the person's organizations (to leave one), and the sign-out buttons. Creating an organization is on /welcome now.
 * Signed out, straight to the sign-in and back.
 */
export const Route = createFileRoute('/session')({
  beforeLoad: ({ context, location }) => requireSession(context.queryClient, location),
  component: SessionPage,
});

function SessionPage() {
  const { me, tenants, tenantsLoading, isLoading } = useSession();

  if (isLoading || !me) {
    return <Typography color="text.secondary">Loading the session…</Typography>;
  }

  return (
    <Stack spacing={2}>
      <ProfileDetails me={me} />
      <OrganizationsPanel tenants={tenants} currentTenantId={me.tenantId} choosing={false} loading={tenantsLoading} />
      <SignOutPanel />
    </Stack>
  );
}
