import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { createFileRoute } from '@tanstack/react-router';
import { CreateEnterprisePanel } from '../features/enterprise/CreateEnterprisePanel';
import { CreateOrganizationForm } from '../features/session/components/CreateOrganizationForm';
import { OrganizationsPanel } from '../features/session/components/OrganizationsPanel';
import { ProfileDetails } from '../features/session/components/ProfileDetails';
import { SignOutPanel } from '../features/session/components/SignOutPanel';
import { useSession } from '../features/session/sessionQuery';
import { requireSession } from '../routing/requireSession';

/**
 * The Session page: Personal settings › Profile (GU-166), in the settings layout, with the person's organizations and
 * Create an organization until GU-167 part 3 gives them their own step. Signed out, straight to the sign-in and back;
 * sign-ins return to the sign-in page now (GU-167), not here.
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

  const choosing = me.tenantId === null && tenants.length > 0;
  const organizations = (
    <OrganizationsPanel tenants={tenants} currentTenantId={me.tenantId} choosing={choosing} loading={tenantsLoading} />
  );

  return (
    <Stack spacing={2}>
      {choosing && organizations}
      <ProfileDetails me={me} />
      {!choosing && organizations}
      <CreateOrganizationForm />
      <CreateEnterprisePanel isSystemAdmin={me.isSystemAdmin ?? false} />
      <SignOutPanel />
    </Stack>
  );
}
