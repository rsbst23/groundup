import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useNavigate, useSearch } from '@tanstack/react-router';
import { useState } from 'react';
import { MembershipStatus, membershipStatusLabel } from '../../api/labels';
import type { TenantMemberDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { PermissionButton } from '../access/PermissionButton';
import { can, missingPermissionText, PermissionKeys } from '../access/permissions';
import { RequirePermission } from '../access/RequirePermission';
import { RequireTenant } from '../access/RequireTenant';
import { toListSearch } from '../list/listSearch';
import { ListTable, type ListColumn, type StatusOption } from '../list/ListTable';
import { useListView, usePageBack } from '../list/useListView';
import { removedNotice } from '../scopeAccess/scopeAccessQuery';
import { scopeKey } from '../scopes/scopeTree';
import { useScopeLevels } from '../scopes/useScopeLevels';
import { useSession } from '../session/sessionQuery';
import { addHere } from './addMembers';
import { AddMembersDialog } from './AddMembersDialog';
import { MEMBER_PANEL_WIDTH, MemberPanel } from './MemberPanel';
import {
  memberCandidatesQueryOptions,
  memberName,
  membersQueryOptions,
  roleChipLabel,
  rolesQueryOptions,
  useMemberActions,
} from './membersQuery';
import { RemoveMemberDialog } from './RemoveMemberDialog';

/**
 * The members of the current scope (GU-105 task 13, mockup 3). Clicking a member opens their details
 * on the right (roles here, permissions, remove); "Add members" adds several people at once.
 */
export function MembersPage() {
  return (
    <RequireTenant purpose="manage its members">
      <RequirePermission permission={PermissionKeys.MembersRead} fallback={<AddOnly />}>
        <MembersTable />
      </RequirePermission>
    </RequireTenant>
  );
}

/**
 * Without auth.members.read the list is hidden, but someone who manages from above may still add
 * members here, themselves included (GU-105: agreed with Rob in task 13). The candidates endpoint
 * answers the same rule as adding, so it decides whether the button shows.
 */
function AddOnly() {
  const { me } = useSession();
  const levels = useScopeLevels();
  const scope = me?.scope;
  const actions = useMemberActions(me?.userId ?? null);
  const [adding, setAdding] = useState(false);
  const [addKey, setAddKey] = useState(0);
  const add = scope ? addHere(scope, levels) : null;
  const probe = useQuery({
    ...memberCandidatesQueryOptions(scope ? scopeKey(scope) : '', { page: 1 }),
    enabled: Boolean(scope && add && add.blocked === null),
    retry: false,
  });
  if (!scope || !add || add.blocked !== null || !probe.isSuccess) {
    return null;
  }
  return (
    <Box sx={{ mt: 2 }}>
      <Typography variant="body2" gutterBottom>
        You can still add members to {scope.name}, yourself included, and give them roles here.
      </Typography>
      <Button
        variant="contained"
        onClick={() => {
          actions.addMembers.reset();
          setAddKey((k) => k + 1);
          setAdding(true);
        }}
      >
        Add members
      </Button>
      <AddMembersDialog
        key={addKey}
        open={adding}
        scopeKey={scopeKey(scope)}
        scopeName={scope.name}
        sourceText={add.sourceText}
        busy={actions.addMembers.isPending}
        onAdd={async (userIds, roleId) => {
          const outcomes = await actions.addMembers.mutateAsync({ userIds, roleId });
          // Adding yourself can change what you may do here
          if (me && userIds.includes(me.userId)) {
            await actions.refreshSession();
          }
          return outcomes;
        }}
        onClose={() => setAdding(false)}
      />
    </Box>
  );
}

interface ActionError {
  title: string;
  error: unknown;
}

/** The list only has Active and Pending members. */
const memberStatusOptions: StatusOption[] = [MembershipStatus.Active, MembershipStatus.Pending].map((value) => ({
  value,
  label: membershipStatusLabel(value),
}));

function MembersTable() {
  const { me, currentTenant } = useSession();
  const tenantId = me!.tenantId!;
  const scope = me!.scope ?? { levelKey: 'tenant', scopeId: tenantId, name: currentTenant?.name ?? 'this organization', chain: [] };
  const levels = useScopeLevels();
  const level = levels.find((l) => l.key === scope.levelKey);
  const navigate = useNavigate({ from: '/s/$scope/members' });
  const view = useListView(useSearch({ from: '/s/$scope/members' }), (search, replace) => void navigate({ search, replace }));
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [adding, setAdding] = useState(false);
  const [addKey, setAddKey] = useState(0);
  const [removing, setRemoving] = useState<TenantMemberDto | null>(null);
  const [actionError, setActionError] = useState<ActionError | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const members = useQuery(membersQueryOptions(tenantId, view.state));
  usePageBack(members.data, members.isPlaceholderData, view);
  const canAssign = can(me, PermissionKeys.RolesAssign);
  const roles = useQuery(rolesQueryOptions(tenantId, can(me, PermissionKeys.RolesRead)));
  const rolesUnavailable = !can(me, PermissionKeys.RolesRead)
    ? missingPermissionText(PermissionKeys.RolesRead)
    : roles.isError
      ? 'The roles could not be loaded.'
      : null;
  const actions = useMemberActions(me!.userId);
  const busy = actions.removeMember.isPending || actions.addRole.isPending || actions.removeRole.isPending;
  const failed = (title: string) => (error: unknown) => setActionError({ title, error });
  // The selected member as the list shows them now, so a role change shows at once after the reload
  const selected = members.data?.items.find((m) => m.userId === selectedId) ?? null;
  const add = addHere(scope, levels);
  // Roles held above count here only when the level inherits them
  const notInherited = level && !level.inheritsRoles && scope.chain.length > 0;

  const columns: ListColumn<TenantMemberDto>[] = [
    {
      label: 'Name',
      sortField: 'displayName',
      render: (member) => (
        <Typography variant="body2">
          {memberName(member)}
          {member.userId === me!.userId && ' (you)'}
        </Typography>
      ),
    },
    { label: 'Email', sortField: 'email', render: (member) => member.email },
    {
      label: 'Status',
      sortField: 'status',
      render: (member) => (
        <Chip
          size="small"
          label={membershipStatusLabel(member.status)}
          color={member.status === MembershipStatus.Pending ? 'warning' : 'success'}
          variant="outlined"
        />
      ),
    },
    {
      label: 'Roles here',
      render: (member) =>
        member.roles.length === 0 ? (
          <Typography variant="body2" color="text.secondary">
            none
          </Typography>
        ) : (
          <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
            {member.roles.map((role) => (
              <Chip key={role.roleId} size="small" label={roleChipLabel(role)} />
            ))}
          </Stack>
        ),
    },
  ];

  return (
    <Box sx={{ mr: selected ? `${MEMBER_PANEL_WIDTH}px` : 0 }}>
      <Paper sx={{ p: 3 }}>
        <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', mb: 1 }}>
          <Typography variant="h5">Members of {scope.name}</Typography>
          {add.blocked === null && (
            <PermissionButton
              permission={PermissionKeys.MembersManage}
              variant="contained"
              onClick={() => {
                actions.addMembers.reset();
                setAddKey((k) => k + 1);
                setAdding(true);
              }}
            >
              Add members
            </PermissionButton>
          )}
        </Stack>
        <Typography color="text.secondary" gutterBottom>
          Active and pending members (invited, not joined yet). Click a member to see their roles here, their
          permissions, or to remove them.
          {add.blocked && ` ${add.blocked}`}
        </Typography>
        {notInherited && (
          <Alert severity="info" sx={{ my: 2 }}>
            {level.name} does not inherit roles: roles held in {scope.chain[0]?.name} do not count here. Give people roles
            in this {level.name.toLowerCase()}.
          </Alert>
        )}
        {actionError && (
          <Stack sx={{ my: 2 }}>
            <ErrorPanel error={actionError.error} title={actionError.title} />
          </Stack>
        )}
        {notice && (
          <Alert severity="info" sx={{ my: 2 }} onClose={() => setNotice(null)}>
            {notice}
          </Alert>
        )}
        {members.isError ? (
          <ErrorPanel error={members.error} title="Could not load the members" />
        ) : (
          <ListTable
            columns={columns}
            rows={members.data?.items}
            rowKey={(member) => member.userId}
            totalRecords={members.data?.totalRecords ?? 0}
            state={view.state}
            onChange={view.change}
            searchLabel="Search name or email"
            statusOptions={memberStatusOptions}
            emptyText="No members."
            onRowClick={(member) => {
              setActionError(null);
              setSelectedId((current) => (current === member.userId ? null : member.userId));
            }}
            selectedKey={selectedId}
          />
        )}
      </Paper>
      <MemberPanel
        member={selected}
        scopeName={scope.name}
        isYou={selected?.userId === me!.userId}
        roles={roles.data}
        rolesUnavailable={rolesUnavailable}
        levelKey={scope.levelKey}
        canAssign={canAssign}
        busy={busy}
        onClose={() => setSelectedId(null)}
        onAddRole={(role) => {
          if (!selected) return;
          setActionError(null);
          actions.addRole.mutate(
            { member: selected, role },
            { onError: failed(`Could not give ${memberName(selected)} the role ${role.name}`) },
          );
        }}
        onRemoveRole={(role) => {
          if (!selected) return;
          setActionError(null);
          actions.removeRole.mutate(
            { member: selected, role },
            { onError: failed(`Could not remove the role ${role.roleName} from ${memberName(selected)}`) },
          );
        }}
        onPermissions={() =>
          selected &&
          void navigate({ to: '/s/$scope/members/$userId/permissions', params: (prev) => ({ ...prev, userId: selected.userId }), search: toListSearch(view.state) })
        }
        onRemove={() => selected && setRemoving(selected)}
      />
      <AddMembersDialog
        key={addKey}
        open={adding}
        scopeKey={scopeKey(scope)}
        scopeName={scope.name}
        sourceText={add.sourceText}
        busy={actions.addMembers.isPending}
        onAdd={(userIds, roleId) => actions.addMembers.mutateAsync({ userIds, roleId })}
        onClose={() => setAdding(false)}
      />
      <RemoveMemberDialog
        member={removing}
        organizationName={scope.name}
        busy={actions.removeMember.isPending}
        onClose={() => setRemoving(null)}
        onConfirm={(member) => {
          setActionError(null);
          setNotice(null);
          actions.removeMember.mutate(member, {
            onError: failed(`Could not remove ${memberName(member)}`),
            onSuccess: (result) => {
              setSelectedId(null);
              setNotice(removedNotice(memberName(member), scope, result.keepsImplicitRole));
            },
            onSettled: () => setRemoving(null),
          });
        }}
      />
    </Box>
  );
}
