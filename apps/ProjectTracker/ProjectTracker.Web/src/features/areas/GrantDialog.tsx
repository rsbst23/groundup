import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { grantAccess } from '../../api/accessGrants';
import type { AreaDto } from '../../api/areas';
import { fieldErrorsFor } from '../../api/errors';
import type { TenantPolicyDto, TenantRoleDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { issuesKey } from '../issues/issuesQuery';
import { AREA_ITEM_TYPE, accessGrantsKey, areasKey } from './areasQuery';

const FIELDS = ['roleId', 'policyId'] as const;

interface GrantDialogProps {
  area: AreaDto;
  /** The roles that can be given in the project. */
  roles: readonly TenantRoleDto[];
  policies: readonly TenantPolicyDto[];
  /** True when the change waits for Apply (Deferred). */
  deferred: boolean;
  onClose: () => void;
}

/**
 * Gives a role a policy on an area (GU-40): the role's members see and change the issues of the area and the areas
 * inside it as the policy allows, never more than their roles allow in the project. A Deny in the policy wins over
 * every Allow.
 */
export function GrantDialog({ area, roles, policies, deferred, onClose }: GrantDialogProps) {
  const queryClient = useQueryClient();
  const [roleId, setRoleId] = useState('');
  const [policyId, setPolicyId] = useState('');
  const grant = useMutation({
    mutationFn: () => grantAccess({ itemType: AREA_ITEM_TYPE, itemId: area.id, roleId, policyId }),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: accessGrantsKey });
      await queryClient.invalidateQueries({ queryKey: areasKey });
      await queryClient.invalidateQueries({ queryKey: issuesKey });
      onClose();
    },
  });
  const { byField } = fieldErrorsFor(grant.error, FIELDS);
  return (
    <Dialog open onClose={grant.isPending ? undefined : onClose} fullWidth maxWidth="xs" aria-labelledby="grant-dialog-title">
      <form
        onSubmit={(event) => {
          event.preventDefault();
          if (roleId && policyId) {
            grant.mutate();
          }
        }}
      >
        <DialogTitle id="grant-dialog-title">Grant on {area.name}</DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ mt: 1 }}>
            <Typography variant="body2" color="text.secondary">
              The role&apos;s members see and change the issues of {area.name} and the areas inside it as the policy says.
            </Typography>
            <TextField
              select
              required
              label="Role"
              size="small"
              value={roleId}
              onChange={(event) => {
                grant.reset();
                setRoleId(event.target.value);
              }}
              error={Boolean(byField.roleId)}
              helperText={byField.roleId}
            >
              {roles.map((role) => (
                <MenuItem key={role.id} value={role.id}>
                  {role.name}
                </MenuItem>
              ))}
            </TextField>
            <TextField
              select
              required
              label="Policy"
              size="small"
              value={policyId}
              onChange={(event) => {
                grant.reset();
                setPolicyId(event.target.value);
              }}
              error={Boolean(byField.policyId)}
              helperText={byField.policyId}
            >
              {policies.map((policy) => (
                <MenuItem key={policy.id} value={policy.id}>
                  {policy.name}
                </MenuItem>
              ))}
            </TextField>
            {deferred && <Alert severity="info">This project applies grant changes on Apply: until then the old grants count.</Alert>}
            {grant.isError && <ErrorPanel error={grant.error} title="Could not grant" placedFields={FIELDS} />}
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose} disabled={grant.isPending}>
            Cancel
          </Button>
          <Button type="submit" variant="contained" disabled={!roleId || !policyId} loading={grant.isPending}>
            Grant
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}
