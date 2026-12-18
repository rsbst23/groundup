import Button from '@mui/material/Button';
import Paper from '@mui/material/Paper';
import Typography from '@mui/material/Typography';
import { useState } from 'react';
import { CreateEnterpriseOrganizationDialog } from './CreateEnterpriseOrganizationDialog';
import { useEnterpriseCreation } from './useEnterpriseCreation';

/**
 * The Session page's way in to creating an enterprise organization (GU-69), for someone the deployment lets create
 * one (auth.enterprise.creation = verified-users). System Admins use System › Organizations instead, so the panel
 * stays hidden for them, and for everyone when the API does not allow it.
 */
export function CreateEnterprisePanel({ isSystemAdmin }: { isSystemAdmin: boolean }) {
  const creation = useEnterpriseCreation(!isSystemAdmin);
  const [open, setOpen] = useState(false);
  if (isSystemAdmin || !creation.data?.allowed) {
    return null;
  }
  return (
    <Paper sx={{ p: 3 }}>
      <Typography variant="h5" gutterBottom>
        Create an enterprise organization
      </Typography>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
        An organization with its own sign-in and address, for a company that manages its own accounts. You invite its
        first admin; you do not become a member.
      </Typography>
      <Button variant="outlined" onClick={() => setOpen(true)}>
        Create an enterprise organization
      </Button>
      {open && <CreateEnterpriseOrganizationDialog addressPattern={creation.data.addressPattern} onClose={() => setOpen(false)} />}
    </Paper>
  );
}
