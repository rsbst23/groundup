import AddIcon from '@mui/icons-material/Add';
import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useNavigate, useSearch } from '@tanstack/react-router';
import { useState } from 'react';
import type { EntityRefDto, TenantMemberDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { ConfirmDialog } from '../common/ConfirmDialog';
import { ListTable, type ListColumn } from '../list/ListTable';
import { useListView, usePageBack } from '../list/useListView';
import { memberName, roleChipLabel } from '../members/membersQuery';
import { useSession } from '../session/sessionQuery';
import { useSessionActions } from '../session/useSessionActions';
import {
  SYSTEM_SCOPE,
  systemGrantableRolesQueryOptions,
  systemMembersQueryOptions,
  useSystemMemberActions,
} from './systemMembersQuery';

/** Why System roles can only be changed from the System scope (the API gives roles at the current scope or below). */
const AT_SYSTEM_ONLY = 'Go to System (top bar) to give or take away System roles.';

/**
 * The System members (GU-105, mockup 4): people who belong to the whole application rather than an
 * organization. Add someone who has signed in by email, give them System roles, remove them. System
 * Admins only (the API refuses everyone else); the last System Admin cannot be removed.
 */
export function SystemMembersPage() {
  const { me } = useSession();
  const { switchScope } = useSessionActions();
  const navigate = useNavigate({ from: '/system-members' });
  const view = useListView(useSearch({ from: '/system-members' }), (search, replace) => void navigate({ search, replace }));
  const atSystem = me?.scope?.levelKey === 'system';
  const members = useQuery({ ...systemMembersQueryOptions(view.state), enabled: me !== null });
  usePageBack(members.data, members.isPlaceholderData, view);
  const roles = useQuery(systemGrantableRolesQueryOptions(me !== null && atSystem));
  const actions = useSystemMemberActions(me?.userId ?? null);
  const [email, setEmail] = useState('');
  const [removing, setRemoving] = useState<TenantMemberDto | null>(null);
  const [actionError, setActionError] = useState<{ title: string; error: unknown } | null>(null);
  const busy = actions.remove.isPending || actions.addRole.isPending || actions.removeRole.isPending;
  const failed = (title: string) => (error: unknown) => setActionError({ title, error });

  if (!me) {
    return (
      <Paper sx={{ p: 3 }}>
        <Alert severity="info">Sign in as a System Admin to manage the System members.</Alert>
      </Paper>
    );
  }

  const columns: ListColumn<TenantMemberDto>[] = [
    {
      label: 'Name',
      sortField: 'displayName',
      render: (member) => (
        <Typography variant="body2">
          {memberName(member)}
          {member.userId === me.userId && ' (you)'}
        </Typography>
      ),
    },
    { label: 'Email', sortField: 'email', render: (member) => member.email },
    {
      label: 'System roles',
      render: (member) => (
        <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
          {member.roles.length === 0 && (
            <Typography variant="body2" color="text.secondary">
              none
            </Typography>
          )}
          {member.roles.map((role) => (
            <Tooltip key={role.roleId} title={atSystem ? '' : AT_SYSTEM_ONLY}>
              <Chip
                size="small"
                label={roleChipLabel(role)}
                disabled={busy}
                onDelete={
                  atSystem
                    ? () => {
                        setActionError(null);
                        actions.removeRole.mutate(
                          { member, role },
                          { onError: failed(`Could not take the role ${role.roleName} from ${memberName(member)}`) },
                        );
                      }
                    : undefined
                }
              />
            </Tooltip>
          ))}
        </Stack>
      ),
    },
    {
      label: 'Actions',
      align: 'right',
      render: (member) => (
        <Stack direction="row" spacing={1} sx={{ justifyContent: 'flex-end' }}>
          <AddSystemRoleMenu
            member={member}
            roles={roles.data}
            atSystem={atSystem}
            busy={busy}
            onAdd={(role) => {
              setActionError(null);
              actions.addRole.mutate({ member, role }, { onError: failed(`Could not give ${memberName(member)} the role ${role.name}`) });
            }}
          />
          <Button
            size="small"
            color="error"
            disabled={busy}
            onClick={() => {
              setActionError(null);
              setRemoving(member);
            }}
          >
            Remove
          </Button>
        </Stack>
      ),
    },
  ];

  return (
    <Paper sx={{ p: 3 }}>
      <Typography variant="h5" gutterBottom>
        System members
      </Typography>
      <Typography color="text.secondary" gutterBottom>
        People who belong to the whole application, not to an organization (for example your support staff). System
        roles count everywhere; the System Admin role is allowed everything. The last System Admin cannot be removed.
      </Typography>
      {!atSystem && (
        <Alert
          severity="info"
          sx={{ my: 2 }}
          action={
            <Button
              color="inherit"
              size="small"
              loading={switchScope.isPending}
              onClick={() => switchScope.mutate({ levelKey: SYSTEM_SCOPE.levelKey, scopeId: SYSTEM_SCOPE.scopeId })}
            >
              Go to System
            </Button>
          }
        >
          You can add and remove System members from here. {AT_SYSTEM_ONLY}
        </Alert>
      )}
      <Stack
        component="form"
        direction="row"
        spacing={1}
        sx={{ my: 2, alignItems: 'flex-start' }}
        onSubmit={(event) => {
          event.preventDefault();
          setActionError(null);
          actions.add.mutate(email.trim(), {
            onSuccess: () => setEmail(''),
            onError: failed(`Could not add ${email.trim()}`),
          });
        }}
      >
        <TextField
          size="small"
          type="email"
          label="Email of someone who has signed in"
          value={email}
          onChange={(event) => setEmail(event.target.value)}
          sx={{ minWidth: 320 }}
        />
        <Button type="submit" variant="contained" disabled={email.trim() === ''} loading={actions.add.isPending}>
          Add
        </Button>
      </Stack>
      {actionError && (
        <Stack sx={{ my: 2 }}>
          <ErrorPanel error={actionError.error} title={actionError.title} />
        </Stack>
      )}
      {members.isError ? (
        <ErrorPanel error={members.error} title="Could not load the System members" />
      ) : (
        <ListTable
          columns={columns}
          rows={members.data?.items}
          rowKey={(member) => member.userId}
          totalRecords={members.data?.totalRecords ?? 0}
          state={view.state}
          onChange={view.change}
          searchLabel="Search name or email"
          emptyText="No System members."
        />
      )}
      <ConfirmDialog
        open={removing !== null}
        title="Remove System member"
        confirmLabel="Remove"
        destructive
        busy={actions.remove.isPending}
        onClose={() => setRemoving(null)}
        onConfirm={() =>
          removing &&
          actions.remove.mutate(removing, {
            onError: failed(`Could not remove ${memberName(removing)}`),
            onSettled: () => setRemoving(null),
          })
        }
      >
        Remove <strong>{removing ? memberName(removing) : ''}</strong> from System? Their System roles are removed. Their
        memberships in organizations stay.
      </ConfirmDialog>
    </Paper>
  );
}

interface AddSystemRoleMenuProps {
  member: TenantMemberDto;
  roles: EntityRefDto[] | undefined;
  atSystem: boolean;
  busy: boolean;
  onAdd: (role: EntityRefDto) => void;
}

/** "+ Role": the System roles the caller may give that the member does not hold yet. */
function AddSystemRoleMenu({ member, roles, atSystem, busy, onAdd }: AddSystemRoleMenuProps) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const held = new Set(member.roles.map((r) => r.roleId));
  const choices = (roles ?? []).filter((r) => !held.has(r.id));
  const button = (
    <Button size="small" startIcon={<AddIcon />} disabled={busy || !atSystem} onClick={(event) => setAnchor(event.currentTarget)}>
      Role
    </Button>
  );
  return (
    <>
      {atSystem ? (
        button
      ) : (
        <Tooltip title={AT_SYSTEM_ONLY}>
          <span>{button}</span>
        </Tooltip>
      )}
      <Menu anchorEl={anchor} open={anchor !== null} onClose={() => setAnchor(null)}>
        {roles === undefined && <MenuItem disabled>Loading roles…</MenuItem>}
        {roles !== undefined && choices.length === 0 && <MenuItem disabled>No other System role you can give</MenuItem>}
        {choices.map((role) => (
          <MenuItem
            key={role.id}
            onClick={() => {
              setAnchor(null);
              onAdd(role);
            }}
          >
            {role.name}
          </MenuItem>
        ))}
      </Menu>
    </>
  );
}
