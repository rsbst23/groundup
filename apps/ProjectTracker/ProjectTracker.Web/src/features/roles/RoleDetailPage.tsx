import Alert from '@mui/material/Alert';
import Chip from '@mui/material/Chip';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useParams } from '@tanstack/react-router';
import { useState, type ReactNode } from 'react';
import { ApiError } from '../../api/errors';
import type { PolicyDto, TenantRoleDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { AdminLink } from '../../routing/adminLinks';
import { useAdminNavigate, usePageSearch } from '../../routing/adminPaths';
import { PermissionButton } from '../access/PermissionButton';
import { can, PermissionKeys } from '../access/permissions';
import { RequirePermission } from '../access/RequirePermission';
import { RequireTenant } from '../access/RequireTenant';
import { ConfirmDialog } from '../common/ConfirmDialog';
import type { ListSearch } from '../list/listSearch';
import { useScopeLevels } from '../scopes/useScopeLevels';
import { useSession } from '../session/sessionQuery';
import { definedInText, forText, inheritedReason } from './roleScope';
import { AttachPolicyDialog } from './AttachPolicyDialog';
import { RoleMembersSection } from './RoleMembersSection';
import { policyCountsText, policyEffectCounts } from './rolePermissionCounts';
import { rolesListSearch, type RoleDetailSearch } from './roleSearch';
import { EditRoleDialog } from './EditRoleDialog';
import {
  allPoliciesQueryOptions,
  attachablePolicies,
  roleQueryOptions,
  rolePermissionsQueryOptions,
  rolePoliciesQueryOptions,
  useRoleActions,
} from './rolesQuery';

/** One role: rename, delete, its policies and the permissions they grant (GU-97). */
export function RoleDetailPage() {
  return (
    <RequireTenant purpose="manage its roles">
      <RequirePermission permission={PermissionKeys.RolesRead}>
        <RoleDetail />
      </RequirePermission>
    </RequireTenant>
  );
}

function RoleDetail() {
  const { me } = useSession();
  const tenantId = me!.tenantId!;
  // The same page under every scope's administration (GU-117): …/admin/roles/{roleId}
  const { roleId } = useParams({ strict: false }) as { roleId: string };
  const listSearch = rolesListSearch(usePageSearch<RoleDetailSearch>());
  const role = useQuery(roleQueryOptions(tenantId, roleId));

  const back = (
    <AdminLink page="roles" search={listSearch}>
      ‹ Roles
    </AdminLink>
  );

  if (role.isPending) {
    return <Paper sx={{ p: 3 }}>{back}</Paper>;
  }
  if (role.isError) {
    const notFound = role.error instanceof ApiError && role.error.status === 404;
    return (
      <Paper sx={{ p: 3 }}>
        {back}
        <Stack sx={{ mt: 2 }}>
          {notFound ? (
            <Alert severity="warning">Role not found. It may have been deleted, or it belongs to another organization.</Alert>
          ) : (
            <ErrorPanel error={role.error} title="Could not load the role" />
          )}
        </Stack>
      </Paper>
    );
  }
  return <RoleContent role={role.data} tenantId={tenantId} back={back} listSearch={listSearch} />;
}

interface RoleContentProps {
  role: TenantRoleDto;
  tenantId: string;
  back: ReactNode;
  listSearch: ListSearch;
}

function RoleContent({ role, tenantId, back, listSearch }: RoleContentProps) {
  const { me } = useSession();
  const navigate = useAdminNavigate();
  const actions = useRoleActions();
  const [editing, setEditing] = useState(false);
  const [dialogKey, setDialogKey] = useState(0);
  const [deleting, setDeleting] = useState(false);
  const [attaching, setAttaching] = useState(false);
  const [detaching, setDetaching] = useState<PolicyDto | null>(null);
  const [actionError, setActionError] = useState<{ title: string; error: unknown } | null>(null);

  const canReadPolicies = can(me, PermissionKeys.PoliciesRead);
  const policies = useQuery(rolePoliciesQueryOptions(tenantId, role.id, !role.isSystem));
  const allPolicies = useQuery(allPoliciesQueryOptions(tenantId, !role.isSystem && canReadPolicies && attaching));
  const permissions = useQuery(rolePermissionsQueryOptions(tenantId, role.id));
  const levels = useScopeLevels();
  // GU-105: a role defined above this scope (built-in Admins included) is read-only here
  const blocked = inheritedReason(role);
  const forLabel = forText(role.assignableLevelKey, me?.scope?.levelKey ?? 'tenant', levels);

  return (
    <Paper sx={{ p: 3 }}>
      {back}
      <Stack direction="row" spacing={1} sx={{ alignItems: 'center', mt: 1 }}>
        <Typography variant="h5">{role.name}</Typography>
        {role.isSystem && <Chip size="small" color="warning" variant="outlined" label="Built-in" />}
        {role.isDefault && <Chip size="small" color="info" variant="outlined" label="default" />}
        <span style={{ flexGrow: 1 }} />
        <PermissionButton
          permission={PermissionKeys.RolesUpdate}
          blockedReason={blocked}
          size="small"
          onClick={() => {
            actions.update.reset();
            setDialogKey((k) => k + 1);
            setEditing(true);
          }}
        >
          {role.isSystem ? 'Edit description' : 'Edit'}
        </PermissionButton>
        {!role.isSystem && (
          <PermissionButton
            permission={PermissionKeys.RolesDelete}
            blockedReason={blocked}
            size="small"
            color="error"
            onClick={() => {
              setActionError(null);
              setDeleting(true);
            }}
          >
            Delete
          </PermissionButton>
        )}
      </Stack>
      <Typography color="text.secondary" gutterBottom>
        {[role.description, `Defined in ${definedInText(role)}`, `For: ${forLabel.toLowerCase()}`].filter(Boolean).join(' · ')}
      </Typography>
      {blocked && !role.isSystem && (
        <Alert severity="info" sx={{ my: 2 }}>
          {blocked} It can still be given to people here.
        </Alert>
      )}

      {actionError && (
        <Stack sx={{ my: 2 }}>
          <ErrorPanel error={actionError.error} title={actionError.title} />
        </Stack>
      )}

      {role.isSystem ? (
        <Alert severity="info" sx={{ my: 2 }}>
          {role.name} is built in and has every permission where it is given. It needs no policies, none can be
          attached, and it cannot be changed.
        </Alert>
      ) : (
        <>
          <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', mt: 3 }}>
            <Typography variant="h6">Policies</Typography>
            <PermissionButton
              // Attaching needs auth.role-policies.create; listing the policies to pick from needs auth.policies.read
              permission={can(me, PermissionKeys.RolePoliciesCreate) ? PermissionKeys.PoliciesRead : PermissionKeys.RolePoliciesCreate}
              blockedReason={blocked}
              size="small"
              variant="contained"
              onClick={() => {
                actions.attach.reset();
                setDialogKey((k) => k + 1);
                setAttaching(true);
              }}
            >
              Attach policy
            </PermissionButton>
          </Stack>
          {policies.isError ? (
            <ErrorPanel error={policies.error} title="Could not load the role's policies" />
          ) : (
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell>Policy</TableCell>
                  <TableCell>Description</TableCell>
                  <TableCell>Permissions</TableCell>
                  <TableCell align="right">Actions</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {policies.isPending && (
                  <TableRow>
                    <TableCell colSpan={4}>Loading…</TableCell>
                  </TableRow>
                )}
                {policies.data?.length === 0 && (
                  <TableRow>
                    <TableCell colSpan={4}>No policies: the role grants no permissions yet.</TableCell>
                  </TableRow>
                )}
                {policies.data?.map((policy) => (
                  <TableRow key={policy.id}>
                    <TableCell>{policy.name}</TableCell>
                    <TableCell>{policy.description ?? ''}</TableCell>
                    <TableCell>{policyCountsText(policyEffectCounts(permissions.data?.permissions, policy.id))}</TableCell>
                    <TableCell align="right">
                      <PermissionButton
                        permission={PermissionKeys.RolePoliciesDelete}
                        blockedReason={blocked}
                        size="small"
                        color="error"
                        disabled={actions.detach.isPending}
                        onClick={() => {
                          setActionError(null);
                          setDetaching(policy);
                        }}
                      >
                        Detach
                      </PermissionButton>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </>
      )}

      {!role.isSystem && (
        <>
          <Typography variant="h6" sx={{ mt: 3 }}>
            Effective permissions
          </Typography>
          {permissions.isError ? (
            <ErrorPanel error={permissions.error} title="Could not load the role's permissions" />
          ) : (
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell>Permission</TableCell>
                  <TableCell>Effect</TableCell>
                  <TableCell>Granted by</TableCell>
                  <TableCell>Denied by</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {permissions.isPending && (
                  <TableRow>
                    <TableCell colSpan={4}>Loading…</TableCell>
                  </TableRow>
                )}
                {permissions.data?.permissions.length === 0 && (
                  <TableRow>
                    <TableCell colSpan={4}>None.</TableCell>
                  </TableRow>
                )}
                {permissions.data?.permissions.map((permission) => {
                  const deniedBy = permission.deniedBy ?? [];
                  return (
                    <TableRow key={permission.key}>
                      <TableCell>
                        <Typography variant="body2">{permission.name}</Typography>
                        <Typography variant="caption" color="text.secondary" sx={{ fontFamily: 'fontFamilyMono' }}>
                          {permission.key}
                        </Typography>
                      </TableCell>
                      <TableCell>
                        {deniedBy.length > 0 ? (
                          <Chip size="small" color="error" label="Denied" />
                        ) : (
                          <Chip size="small" color="success" variant="outlined" label="Allowed" />
                        )}
                      </TableCell>
                      <TableCell>{permission.grantedBy.map((p) => p.name).join(', ')}</TableCell>
                      <TableCell>{deniedBy.map((p) => p.name).join(', ')}</TableCell>
                    </TableRow>
                  );
                })}
              </TableBody>
            </Table>
          )}
        </>
      )}

      <RoleMembersSection role={role} tenantId={tenantId} />

      <EditRoleDialog
        key={`edit-${dialogKey}`}
        role={role}
        open={editing}
        busy={actions.update.isPending}
        error={actions.update.error}
        onClose={() => setEditing(false)}
        onSubmit={(request) => actions.update.mutate({ roleId: role.id, request }, { onSuccess: () => setEditing(false) })}
      />

      <AttachPolicyDialog
        key={`attach-${dialogKey}`}
        roleName={role.name}
        choices={allPolicies.data && policies.data ? attachablePolicies(allPolicies.data, policies.data) : undefined}
        open={attaching}
        busy={actions.attach.isPending}
        error={actions.attach.error ?? (allPolicies.isError ? allPolicies.error : null)}
        onClose={() => setAttaching(false)}
        onSubmit={(policyId) => actions.attach.mutate({ roleId: role.id, policyId }, { onSuccess: () => setAttaching(false) })}
      />

      <ConfirmDialog
        open={detaching !== null}
        title="Detach policy"
        confirmLabel="Detach"
        destructive
        busy={actions.detach.isPending}
        onClose={() => setDetaching(null)}
        onConfirm={() =>
          detaching &&
          actions.detach.mutate(
            { roleId: role.id, policyId: detaching.id },
            {
              onError: (error) => setActionError({ title: `Could not detach ${detaching.name}`, error }),
              onSettled: () => setDetaching(null),
            },
          )
        }
      >
        Detach <strong>{detaching?.name}</strong> from {role.name}? People with the role lose the permissions only this
        policy grants, at once.
      </ConfirmDialog>

      <ConfirmDialog
        open={deleting}
        title="Delete role"
        confirmLabel="Delete"
        destructive
        busy={actions.remove.isPending}
        onClose={() => setDeleting(false)}
        onConfirm={() =>
          actions.remove.mutate(
            { roleId: role.id, leave: () => navigate({ page: 'roles', search: listSearch }) },
            {
              onError: (error) => setActionError({ title: `Could not delete the role ${role.name}`, error }),
              onSettled: () => setDeleting(false),
            },
          )
        }
      >
        Delete the role <strong>{role.name}</strong>? Only a role nobody holds, that no invitation or join link grants and
        that is not the default can be deleted.
      </ConfirmDialog>
    </Paper>
  );
}
