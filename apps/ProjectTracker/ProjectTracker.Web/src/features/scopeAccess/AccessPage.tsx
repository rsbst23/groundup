import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import type { SessionScopeDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { can, missingPermissionText, PermissionKeys } from '../access/permissions';
import { RequireTenant } from '../access/RequireTenant';
import { rolesQueryOptions } from '../members/membersQuery';
import { useSession } from '../session/sessionQuery';
import { accessText, implicitRoleChoices, implicitRoleParent, implicitRoleQueryOptions, useSetImplicitRole } from './scopeAccessQuery';

/** The value of the "No access" choice in the select. */
const NONE = 'none';

/**
 * Who can open this scope without being a member (GU-116): no one (private), or every member of the
 * parent scope with one role. GU-113 turns this into a project's Private, Limited and Open.
 */
export function AccessPage() {
  const { me } = useSession();
  return (
    <RequireTenant purpose="see who can open it">
      {me?.scope && implicitRoleParent(me.scope) ? (
        <AccessBox scope={me.scope} parent={implicitRoleParent(me.scope)!} />
      ) : (
        <Paper sx={{ p: 3 }}>
          <Typography variant="h5" gutterBottom>
            Access
          </Typography>
          <Alert severity="info">
            Only scopes inside an organization (a workspace, or an organization under another one) can give the members
            above them a role. People join this one by invitation or a join link.
          </Alert>
        </Paper>
      )}
    </RequireTenant>
  );
}

function AccessBox({ scope, parent }: { scope: SessionScopeDto; parent: { name: string } }) {
  const { me } = useSession();
  const tenantId = me!.tenantId!;
  const canChange = can(me, PermissionKeys.RolesAssign);
  const current = useQuery(implicitRoleQueryOptions(scope));
  const roles = useQuery(rolesQueryOptions(tenantId, canChange && can(me, PermissionKeys.RolesRead)));
  const save = useSetImplicitRole(scope);
  const [choice, setChoice] = useState<string | null>(null);
  const shown = choice ?? current.data?.roleId ?? NONE;
  const choices = implicitRoleChoices(roles.data ?? [], scope.levelKey);
  // A role set by someone else that this caller cannot list still shows by name
  const currentMissing = current.data && !choices.some((r) => r.id === current.data!.roleId);

  if (current.isError) {
    return <ErrorPanel error={current.error} title="Could not load who can open this scope" />;
  }

  return (
    <Paper sx={{ p: 3 }}>
      <Typography variant="h5" gutterBottom>
        Access to {scope.name}
      </Typography>
      <Typography color="text.secondary" gutterBottom>
        Members of {parent.name} can open {scope.name} with a role, without being added one by one. People on the
        Members page keep their own roles too; a Deny in any of their roles still wins.
      </Typography>
      <Alert severity="info" sx={{ my: 2 }}>
        {current.isPending ? 'Loading…' : accessText(current.data ?? null, parent.name, scope.name)}
      </Alert>
      <Stack direction="row" spacing={2} sx={{ alignItems: 'flex-start', maxWidth: 560 }}>
        <TextField
          select
          label={`Members of ${parent.name}`}
          size="small"
          fullWidth
          value={shown}
          onChange={(event) => setChoice(event.target.value)}
          disabled={!canChange || current.isPending || save.isPending}
          helperText={
            !canChange
              ? missingPermissionText(PermissionKeys.RolesAssign)
              : 'Roles given to people in this scope. Built-in Admin roles cannot be given to everyone.'
          }
        >
          <MenuItem value={NONE}>No access (private)</MenuItem>
          {currentMissing && <MenuItem value={current.data!.roleId}>{current.data!.roleName}</MenuItem>}
          {choices.map((role) => (
            <MenuItem key={role.id} value={role.id}>
              {role.name}
            </MenuItem>
          ))}
        </TextField>
        <Button
          variant="contained"
          loading={save.isPending}
          disabled={!canChange || choice === null || shown === (current.data?.roleId ?? NONE)}
          onClick={() =>
            save.mutate(shown === NONE ? null : shown, {
              onSuccess: () => setChoice(null),
            })
          }
        >
          Save
        </Button>
      </Stack>
      {save.isError && (
        <Stack sx={{ mt: 2 }}>
          <ErrorPanel error={save.error} title="Could not change who can open this scope" />
        </Stack>
      )}
    </Paper>
  );
}
