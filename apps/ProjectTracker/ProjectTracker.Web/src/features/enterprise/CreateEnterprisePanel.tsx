import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Link from '@mui/material/Link';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemText from '@mui/material/ListItemText';
import Paper from '@mui/material/Paper';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { listCreatedByMe, type CreatedEnterpriseOrganizationDto } from '../../api/enterprise';
import { ErrorPanel } from '../../components/ErrorPanel';
import { CreateEnterpriseOrganizationDialog } from './CreateEnterpriseOrganizationDialog';
import { createdOrganizationSummary } from './firstAdmin';
import { FirstAdminInvitationDialog } from './FirstAdminInvitationDialog';
import { createdByMeKey, useEnterpriseCreation } from './useEnterpriseCreation';

/**
 * The Session page's way in to creating an enterprise organization (GU-69), for someone the deployment lets create
 * one (auth.enterprise.creation = verified-users), and the organizations they created (part 3): each with its first
 * admin's status and, until a first admin joins, the First admin panel to resend or replace the invitation, so they
 * never need our staff. System Admins use System › Organizations instead, so the panel stays hidden for them; it is
 * hidden for everyone else with nothing to create or show.
 */
export function CreateEnterprisePanel({ isSystemAdmin, bare = false }: { isSystemAdmin: boolean; bare?: boolean }) {
  const creation = useEnterpriseCreation(!isSystemAdmin);
  const created = useQuery({
    queryKey: createdByMeKey,
    queryFn: ({ signal }) => listCreatedByMe(signal),
    enabled: !isSystemAdmin,
  });
  const [open, setOpen] = useState(false);
  const [managing, setManaging] = useState<CreatedEnterpriseOrganizationDto | null>(null);
  const mine = created.data ?? [];
  const allowed = creation.data?.allowed ?? false;
  if (isSystemAdmin || (!allowed && mine.length === 0 && !created.isError)) {
    return null;
  }

  // On /welcome it is a part of the page's card (GU-167), not a card of its own
  const Frame = bare ? Box : Paper;
  return (
    <Frame sx={bare ? {} : { p: 3 }}>
      <Typography variant={bare ? 'h6' : 'h5'} component="h2" gutterBottom>
        {allowed ? 'Create an enterprise organization' : 'Your enterprise organizations'}
      </Typography>
      {allowed && (
        <>
          <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
            An organization with its own sign-in and address, for a company that manages its own accounts. You invite its
            first admin; you do not become a member.
          </Typography>
          <Button variant="outlined" onClick={() => setOpen(true)}>
            Create an enterprise organization
          </Button>
        </>
      )}
      {created.isError && <ErrorPanel error={created.error} title="Could not load your enterprise organizations" />}
      {mine.length > 0 && (
        <>
          {allowed && (
            <Typography variant="subtitle1" sx={{ mt: 3 }}>
              Your enterprise organizations
            </Typography>
          )}
          <List aria-label="Your enterprise organizations" dense>
            {mine.map((organization) => {
              const summary = createdOrganizationSummary(organization.firstAdminInvitation);
              return (
                <ListItem
                  key={organization.id}
                  disableGutters
                  secondaryAction={
                    summary.canManageFirstAdmin && (
                      <Button size="small" onClick={() => setManaging(organization)}>
                        First admin
                      </Button>
                    )
                  }
                >
                  <ListItemText
                    primary={organization.name}
                    secondary={
                      <>
                        {organization.address && (
                          <>
                            <Link href={organization.address}>{organization.address}</Link>
                            {' · '}
                          </>
                        )}
                        {summary.text}
                      </>
                    }
                  />
                </ListItem>
              );
            })}
          </List>
        </>
      )}
      {open && creation.data && (
        <CreateEnterpriseOrganizationDialog addressPattern={creation.data.addressPattern} onClose={() => setOpen(false)} />
      )}
      {managing && (
        <FirstAdminInvitationDialog tenantId={managing.id} organizationName={managing.name} onClose={() => setManaging(null)} />
      )}
    </Frame>
  );
}
