import Alert from '@mui/material/Alert';
import Chip from '@mui/material/Chip';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useQueries, useQuery } from '@tanstack/react-query';
import { listScopeChildren } from '../../api/scopes';
import { useNavigate, useParams, useSearch } from '@tanstack/react-router';
import { EffectiveDecision, effectiveDecisionLabel, MembershipStatus, membershipStatusLabel } from '../../api/labels';
import type { EffectivePermissionDto } from '../../api/types';
import { ApiError } from '../../api/errors';
import { ErrorPanel } from '../../components/ErrorPanel';
import { RouterLink } from '../../components/RouterLink';
import { PermissionKeys } from '../access/permissions';
import { RequirePermission } from '../access/RequirePermission';
import { RequireTenant } from '../access/RequireTenant';
import { ListTable, type ListColumn, type StatusOption } from '../list/ListTable';
import { usePageBack, type ListView } from '../list/useListView';
import { permissionModulesQueryOptions } from '../policies/policiesQuery';
import { useSession } from '../session/sessionQuery';
import { childLevels, scopeKey } from '../scopes/scopeTree';
import { useScopeLevels } from '../scopes/useScopeLevels';
import { membersListSearch, parseAt, toMemberPermissionsSearch, toMemberPermissionsState, whyLines } from './memberPermissions';
import { memberName, memberPermissionsQueryOptions, memberQueryOptions } from './membersQuery';

/** The route's id (the trailing underscore keeps it out of members); its path is /s/$scope/members/$userId/permissions. */
const ROUTE = '/s/$scope/members_/$userId/permissions';

const effectOptions: StatusOption[] = [EffectiveDecision.Allowed, EffectiveDecision.Denied, EffectiveDecision.NotGranted].map(
  (value) => ({ value, label: effectiveDecisionLabel(value) }),
);

/**
 * A member's effective permissions and why (GU-103): every permission with its outcome and the
 * grants behind it, using the same rule as the server's checks. Read-only.
 */
export function MemberPermissionsPage() {
  return (
    <RequireTenant purpose="see its members' permissions">
      <RequirePermission permission={PermissionKeys.MembersRead}>
        <RequirePermission permission={PermissionKeys.PermissionsRead}>
          <MemberPermissions />
        </RequirePermission>
      </RequirePermission>
    </RequireTenant>
  );
}

function MemberPermissions() {
  const { me } = useSession();
  const tenantId = me!.tenantId!;
  const { userId } = useParams({ from: ROUTE });
  const search = useSearch({ from: ROUTE });
  const navigate = useNavigate({ from: '/s/$scope/members/$userId/permissions' });
  const member = useQuery(memberQueryOptions(tenantId, userId));

  const state = toMemberPermissionsState(search.permissions);
  const view: ListView = {
    state,
    change: (next, options) =>
      void navigate({
        search: (prev) => ({ ...prev, permissions: toMemberPermissionsSearch({ ...next, module: state.module }) }),
        replace: options?.replace ?? false,
      }),
  };
  const setModule = (module: string | undefined) =>
    void navigate({ search: (prev) => ({ ...prev, permissions: toMemberPermissionsSearch({ ...state, module, page: 1 }) }) });
  const at = parseAt(search.at);
  const setAt = (next: string | undefined) => void navigate({ search: (prev) => ({ ...prev, at: next }) });
  const permissions = useQuery({ ...memberPermissionsQueryOptions(tenantId, userId, state, at), enabled: member.isSuccess });
  usePageBack(permissions.data, permissions.isPlaceholderData, view);
  const modules = useQuery(permissionModulesQueryOptions());

  const back = (
    <RouterLink from="/s/$scope/members/$userId/permissions" to="/s/$scope/members" search={membersListSearch(search)}>
      ‹ Members
    </RouterLink>
  );

  if (member.isPending) {
    return <Paper sx={{ p: 3 }}>{back}</Paper>;
  }
  if (member.isError) {
    const notFound = member.error instanceof ApiError && member.error.status === 404;
    return (
      <Paper sx={{ p: 3 }}>
        {back}
        <Stack sx={{ mt: 2 }}>
          {notFound ? (
            <Alert severity="warning">Not a member of this organization. They may have been removed.</Alert>
          ) : (
            <ErrorPanel error={member.error} title="Could not load the member" />
          )}
        </Stack>
      </Paper>
    );
  }

  const columns: ListColumn<EffectivePermissionDto>[] = [
    {
      label: 'Permission',
      sortField: 'name',
      render: (row) => (
        <>
          <Typography variant="body2">{row.name}</Typography>
          <Typography variant="caption" color="text.secondary" sx={{ fontFamily: 'monospace' }}>
            {row.key}
          </Typography>
        </>
      ),
    },
    { label: 'Module', sortField: 'module', render: (row) => row.module },
    {
      label: 'Effect',
      sortField: 'effect',
      render: (row) => (
        <Chip
          size="small"
          label={effectiveDecisionLabel(row.effect)}
          color={row.effect === EffectiveDecision.Allowed ? 'success' : row.effect === EffectiveDecision.Denied ? 'error' : 'default'}
          variant={row.effect === EffectiveDecision.Denied ? 'filled' : 'outlined'}
        />
      ),
    },
    {
      label: 'Why',
      render: (row) => (
        <Stack spacing={0.25}>
          {whyLines(row).map((line, index) => (
            <Typography key={index} variant="body2" color={line.includes('not counted') ? 'text.secondary' : undefined}>
              {line}
            </Typography>
          ))}
        </Stack>
      ),
    },
  ];

  return (
    <Paper sx={{ p: 3 }}>
      {back}
      <Stack direction="row" spacing={1} sx={{ alignItems: 'center', mt: 1 }}>
        <Typography variant="h5">Permissions of {memberName(member.data)}</Typography>
        <Chip
          size="small"
          variant="outlined"
          label={membershipStatusLabel(member.data.status)}
          color={member.data.status === MembershipStatus.Pending ? 'warning' : 'success'}
        />
      </Stack>
      <Typography color="text.secondary">{member.data.email}</Typography>
      <Typography color="text.secondary" gutterBottom>
        Every permission with its outcome and the grants behind it, at the scope chosen below. A Deny wins over any
        Allow; an Admin is allowed everything not denied, and a Deny in their own scope does not count for them.
      </Typography>
      {member.data.status === MembershipStatus.Pending && (
        <Alert severity="warning" sx={{ my: 2 }}>
          Roles have no effect until the invitation is accepted.
        </Alert>
      )}

      {permissions.isError ? (
        <ErrorPanel error={permissions.error} title="Could not load the permissions" />
      ) : (
        <ListTable
          columns={columns}
          rows={permissions.data?.items}
          rowKey={(row) => row.key}
          totalRecords={permissions.data?.totalRecords ?? 0}
          state={view.state}
          onChange={view.change}
          searchLabel="Search key or name"
          statusOptions={effectOptions}
          statusLabel="Effect"
          filters={
            <>
              <ScopeSelect value={search.at} onChange={setAt} />
              <TextField
                select
                size="small"
                label="Module"
                value={state.module ?? ''}
                onChange={(event) => setModule(event.target.value || undefined)}
                sx={{ minWidth: 160 }}
              >
                <MenuItem value="">All</MenuItem>
                {(modules.data ?? []).map((module) => (
                  <MenuItem key={module} value={module}>
                    {module}
                  </MenuItem>
                ))}
              </TextField>
            </>
          }
          emptyText="No permissions match."
        />
      )}
    </Paper>
  );
}

/**
 * Where the permissions are explained (GU-105): the current scope, or a scope directly below it (the
 * first 100 of each level). The API accepts the current scope or any scope below it.
 */
function ScopeSelect({ value, onChange }: { value: string | undefined; onChange: (at: string | undefined) => void }) {
  const { me } = useSession();
  const levels = useScopeLevels();
  const scope = me?.scope;
  const below = scope ? childLevels(levels, scope.levelKey) : [];
  const children = useQueries({
    queries: below.map((level) => ({
      queryKey: ['scopes', 'children', scope ? scopeKey(scope) : '', level.key] as const,
      queryFn: ({ signal }: { signal: AbortSignal }) => listScopeChildren(scope!, level.key, 1, 100, signal),
      enabled: Boolean(scope),
    })),
  });
  if (!scope) {
    return null;
  }
  const options = children.flatMap((result) => result.data?.items ?? []);
  return (
    <TextField
      select
      size="small"
      label="At"
      value={value ?? ''}
      onChange={(event) => onChange(event.target.value || undefined)}
      sx={{ minWidth: 200 }}
    >
      <MenuItem value="">{scope.name} (here)</MenuItem>
      {options.map((option) => (
        <MenuItem key={scopeKey(option)} value={scopeKey(option)}>
          {option.name} ({option.levelKey})
        </MenuItem>
      ))}
    </TextField>
  );
}