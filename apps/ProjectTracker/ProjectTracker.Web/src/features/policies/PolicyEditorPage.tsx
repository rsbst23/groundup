import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableHead from '@mui/material/TableHead';
import TablePagination from '@mui/material/TablePagination';
import TableRow from '@mui/material/TableRow';
import TextField from '@mui/material/TextField';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import Tooltip from '@mui/material/Tooltip';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useBlocker, useParams } from '@tanstack/react-router';
import { useMemo, useState, type ReactNode } from 'react';
import { ApiError } from '../../api/errors';
import { ADD_ALL_LIMIT, listAllPermissions, listPermissionsByKeys, type CatalogState } from '../../api/policies';
import { PermissionAccessLevel, PermissionEffect, type PermissionDto, type PolicyDetailDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { AdminLink } from '../../routing/adminLinks';
import { useAdminNavigate, usePageSearch } from '../../routing/adminPaths';
import { PermissionButton } from '../access/PermissionButton';
import { can, PermissionKeys } from '../access/permissions';
import { RequirePermission } from '../access/RequirePermission';
import { RequireTenant } from '../access/RequireTenant';
import { ConfirmDialog } from '../common/ConfirmDialog';
import type { ListSearch } from '../list/listSearch';
import { ListTable, type ListColumn } from '../list/ListTable';
import { usePageBack, type ListView } from '../list/useListView';
import { useSession } from '../session/sessionQuery';
import {
  permissionCatalogQueryOptions,
  permissionModulesQueryOptions,
  permissionResourcesQueryOptions,
  policyQueryOptions,
  usePolicyActions,
} from './policiesQuery';
import { PolicyInfoDialog } from './PolicyInfoDialog';
import { policiesListSearch, toCatalogSearch, toCatalogState, type PolicyEditorSearch } from './policySearch';
import {
  addKeys,
  changes,
  currentKeys,
  effectCounts,
  isDirty,
  levelCounts,
  missingFor,
  missingRequires,
  removeKey,
  rollUpKeys,
  type RollUp,
  setEffect,
  startWorkingSet,
  toRequest,
  undoRemoval,
  workingRows,
  type WorkingSet,
} from './workingSet';

/** The label of an access level (GU-118). */
const LEVEL_LABELS: Record<number, string> = {
  [PermissionAccessLevel.Read]: 'Read',
  [PermissionAccessLevel.Write]: 'Write',
  [PermissionAccessLevel.PermissionsManagement]: 'Permissions management',
};

/** The right side's page size; it is the policy's own set, paged in the browser. */
const WORKING_PAGE_SIZE = 25;

/** One policy: its name, the roles using it, and its permissions chosen from the catalogue (GU-97d). */
export function PolicyEditorPage() {
  return (
    <RequireTenant purpose="manage its policies">
      <RequirePermission permission={PermissionKeys.PoliciesRead}>
        <RequirePermission permission={PermissionKeys.PermissionsRead}>
          <PolicyEditor />
        </RequirePermission>
      </RequirePermission>
    </RequireTenant>
  );
}

function PolicyEditor() {
  const { me } = useSession();
  const tenantId = me!.tenantId!;
  // The same page under every scope's administration (GU-117): …/admin/policies/{policyId}
  const { policyId } = useParams({ strict: false }) as { policyId: string };
  const listSearch = policiesListSearch(usePageSearch<PolicyEditorSearch>());
  const policy = useQuery(policyQueryOptions(tenantId, policyId));

  const back = (
    <AdminLink page="policies" search={listSearch}>
      ‹ Policies
    </AdminLink>
  );

  if (policy.isPending) {
    return <Paper sx={{ p: 3 }}>{back}</Paper>;
  }
  if (policy.isError) {
    const notFound = policy.error instanceof ApiError && policy.error.status === 404;
    return (
      <Paper sx={{ p: 3 }}>
        {back}
        <Stack sx={{ mt: 2 }}>
          {notFound ? (
            <Alert severity="warning">Policy not found. It may have been deleted, or it belongs to another organization.</Alert>
          ) : (
            <ErrorPanel error={policy.error} title="Could not load the policy" />
          )}
        </Stack>
      </Paper>
    );
  }
  // Keyed by the saved set and effects, so a reload after saving starts a fresh working set
  const savedKey = policy.data.permissions.map((p) => `${p.key}:${p.effect}`).sort().join(',');
  return <PolicyContent key={`${policy.data.id}:${savedKey}`} policy={policy.data} back={back} listSearch={listSearch} />;
}

interface PolicyContentProps {
  policy: PolicyDetailDto;
  back: ReactNode;
  listSearch: ListSearch;
}

function PolicyContent({ policy, back, listSearch }: PolicyContentProps) {
  const { me } = useSession();
  // GU-105: a policy defined above the current scope is read-only here
  const readOnly =
    policy.ownerScopeId && me?.scope && policy.ownerScopeId !== me.scope.scopeId
      ? 'This policy is defined in a scope above this one. Change it there.'
      : null;
  const canWrite = can(me, PermissionKeys.PoliciesUpdate) && !readOnly;
  const navigate = useAdminNavigate();
  const search = usePageSearch<PolicyEditorSearch>();
  const actions = usePolicyActions();

  const [ws, setWs] = useState<WorkingSet>(() => startWorkingSet(policy.permissions.map((p) => [p.key, p.effect] as const)));
  // Names for the right side: the saved permissions, plus every catalogue row seen
  const [known, setKnown] = useState<Map<string, PermissionDto>>(() => new Map(policy.permissions.map((p) => [p.key, p])));
  const [editing, setEditing] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const [actionError, setActionError] = useState<{ title: string; error: unknown } | null>(null);
  const dirty = isDirty(ws);
  const current = currentKeys(ws);
  const counts = effectCounts(ws);

  // Leaving the page (not just changing the catalogue's view) with unsaved changes asks first
  useBlocker({
    shouldBlockFn: ({ current: from, next }) =>
      dirty && from.pathname !== next.pathname && !window.confirm('Discard the unsaved changes to this policy?'),
    enableBeforeUnload: () => dirty,
  });

  // ── Available (the catalogue, paged on the server) ──
  const catalogState = toCatalogState(search.available);
  const catalogView: ListView = {
    state: catalogState,
    change: (state, options) =>
      void navigate({
        search: {
          ...search,
          available: toCatalogSearch({ ...state, module: catalogState.module, resource: catalogState.resource, level: catalogState.level }),
        },
        replace: options?.replace ?? false,
      }),
  };
  // A change of module drops the resource: it may not exist there
  const setFilters = (change: Partial<Pick<CatalogState, 'module' | 'resource' | 'level'>>) =>
    void navigate({ search: { ...search, available: toCatalogSearch({ ...catalogState, ...change, page: 1 }) } });
  const catalog = useQuery(permissionCatalogQueryOptions(catalogState as CatalogState));
  usePageBack(catalog.data, catalog.isPlaceholderData, catalogView);
  const modules = useQuery(permissionModulesQueryOptions());
  const resources = useQuery(permissionResourcesQueryOptions(catalogState.module));

  const remember = (permissions: PermissionDto[]) =>
    setKnown((map) => {
      if (permissions.every((p) => map.has(p.key))) {
        return map;
      }
      const next = new Map(map);
      for (const p of permissions) {
        next.set(p.key, p);
      }
      return next;
    });

  const add = (permissions: PermissionDto[]) => {
    remember(permissions);
    setWs((set) => addKeys(set, permissions.map((p) => p.key)));
  };

  // "Add all matching" and the roll-ups fetch the permissions first, then add them as unsaved changes
  const [bulkBusy, setBulkBusy] = useState(false);
  const addMany = async (state: CatalogState, failTitle: string, rollUp?: RollUp) => {
    setActionError(null);
    setBulkBusy(true);
    try {
      const all = await listAllPermissions({ ...state, page: 1, sort: undefined });
      const covered = rollUp ? new Set(rollUpKeys(all, rollUp)) : null;
      add(covered ? all.filter((p) => covered.has(p.key)) : all);
    } catch (error) {
      setActionError({ title: failTitle, error });
    } finally {
      setBulkBusy(false);
    }
  };
  // A roll-up is the whole module whatever the other filters say
  const addRollUp = (rollUp: RollUp) =>
    addMany({ page: 1, module: catalogState.module }, `Could not add the ${catalogState.module ?? ''} permissions`, rollUp);

  // Advice (GU-118): what the allowed permissions ask for and the policy lacks. It never blocks Save.
  // Permissions the advice names but the page has not seen are fetched by key (names and their own advice)
  const [fetchedKeys, setFetchedKeys] = useState<string[]>([]);
  const fetched = useQuery({
    queryKey: ['permissions', 'by-keys', fetchedKeys] as const,
    queryFn: ({ signal }) => listPermissionsByKeys(fetchedKeys, signal),
    enabled: fetchedKeys.length > 0,
    staleTime: Infinity,
    placeholderData: keepPreviousData,
  });
  const lookup = useMemo(() => {
    const merged = new Map(known);
    for (const p of fetched.data ?? []) {
      merged.set(p.key, p);
    }
    return merged;
  }, [known, fetched.data]);
  const missing = missingRequires(ws, lookup);
  const unseen = useMemo(() => {
    const asked = new Set<string>();
    for (const key of current) {
      for (const required of lookup.get(key)?.requires ?? []) {
        if (!lookup.has(required)) {
          asked.add(required);
        }
      }
    }
    return [...asked].sort();
  }, [current, lookup]);
  const unseenId = unseen.join(',');
  if (unseenId !== fetchedKeys.filter((k) => unseen.includes(k)).join(',') && unseen.length > 0) {
    // Asking for the keys not yet seen, on top of those already fetched (setState while rendering, guarded)
    setFetchedKeys([...new Set([...fetchedKeys, ...unseen])].sort());
  }
  const nameOf = (key: string) => lookup.get(key)?.name ?? key;
  const addKeysOnly = (keys: string[]) => setWs((set) => addKeys(set, keys));
  const levels = levelCounts(ws, (key) => lookup.get(key)?.accessLevel);

  const availableColumns: ListColumn<PermissionDto>[] = [
    { label: 'Name', sortField: 'name', render: (p) => p.name },
    {
      label: 'Key',
      sortField: 'key',
      render: (p) => (
        <Typography variant="body2" sx={{ fontFamily: 'fontFamilyMono' }}>
          {p.key}
        </Typography>
      ),
    },
    { label: 'Module', sortField: 'module', render: (p) => p.module },
    { label: 'Resource', sortField: 'resource', render: (p) => p.resource },
    { label: 'Access level', sortField: 'accessLevel', render: (p) => LEVEL_LABELS[p.accessLevel] ?? p.accessLevel },
    {
      label: '',
      align: 'right',
      render: (p) =>
        current.has(p.key) ? (
          <Typography variant="caption" color="text.secondary">
            In policy
          </Typography>
        ) : (
          <PermissionButton permission={PermissionKeys.PoliciesUpdate} blockedReason={readOnly} size="small" onClick={() => add([p])}>
            Add ›
          </PermissionButton>
        ),
    },
  ];

  // ── In this policy (the working set, paged in the browser) ──
  const [workingQ, setWorkingQ] = useState('');
  const [workingPage, setWorkingPage] = useState(0);
  const rows = useMemo(() => {
    const q = workingQ.trim().toLowerCase();
    return workingRows(ws)
      .map((row) => ({ ...row, permission: known.get(row.key) }))
      .filter(
        (row) =>
          !q ||
          row.key.toLowerCase().includes(q) ||
          (row.permission?.name.toLowerCase().includes(q) ?? false) ||
          (row.permission?.description?.toLowerCase().includes(q) ?? false),
      )
      .sort((a, b) => (a.permission?.name ?? a.key).localeCompare(b.permission?.name ?? b.key));
  }, [ws, known, workingQ]);
  const shownPage = Math.min(workingPage, Math.max(0, Math.ceil(rows.length / WORKING_PAGE_SIZE) - 1));
  const pageRows = rows.slice(shownPage * WORKING_PAGE_SIZE, (shownPage + 1) * WORKING_PAGE_SIZE);
  const pending = changes(ws);

  const save = () => {
    setActionError(null);
    const body = toRequest(ws);
    actions.setPermissions.mutate(
      { policyId: policy.id, keys: body.permissionKeys, deniedKeys: body.deniedPermissionKeys },
      { onError: (error) => setActionError({ title: 'Could not save the permissions', error }) },
    );
  };

  return (
    <Paper sx={{ p: 3 }}>
      {back}
      <Stack direction="row" spacing={1} sx={{ alignItems: 'center', mt: 1 }}>
        <Typography variant="h5">{policy.name}</Typography>
        <span style={{ flexGrow: 1 }} />
        <PermissionButton
          permission={PermissionKeys.PoliciesUpdate} blockedReason={readOnly}
          size="small"
          onClick={() => {
            actions.update.reset();
            setEditing(true);
          }}
        >
          Edit
        </PermissionButton>
        <PermissionButton
          permission={PermissionKeys.PoliciesUpdate} blockedReason={readOnly}
          size="small"
          color="error"
          onClick={() => {
            setActionError(null);
            setDeleting(true);
          }}
        >
          Delete
        </PermissionButton>
      </Stack>
      {policy.description && <Typography color="text.secondary">{policy.description}</Typography>}
      {readOnly && (
        <Alert severity="info" sx={{ my: 2 }}>
          {readOnly} It can still be attached to roles here.
        </Alert>
      )}
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {policy.roles.length === 0 ? 'No role uses this policy.' : 'Used by: '}
        {policy.roles.map((role, index) => (
          <span key={role.id}>
            {index > 0 && ', '}
            <AdminLink page={`roles/${role.id}`}>
              {role.name}
            </AdminLink>
          </span>
        ))}
      </Typography>

      <Alert
        severity={dirty ? 'warning' : 'info'}
        sx={{ my: 2 }}
        action={
          canWrite && (
            <Stack direction="row" spacing={1}>
              <Button size="small" color="inherit" disabled={!dirty || actions.setPermissions.isPending} onClick={() => setWs(startWorkingSet(ws.saved))}>
                Discard
              </Button>
              <Button size="small" variant="contained" disabled={!dirty} loading={actions.setPermissions.isPending} onClick={save}>
                Save
              </Button>
            </Stack>
          )
        }
      >
        {counts.allowed} allowed · {counts.denied} denied
        {dirty &&
          ` · unsaved changes: +${pending.added.length}, −${pending.removed.length}` +
            (pending.changed.length > 0 ? `, ${pending.changed.length} effect ${pending.changed.length === 1 ? 'change' : 'changes'}` : '')}
        <Typography variant="body2" component="div">
          Read {levels[PermissionAccessLevel.Read]} · Write {levels[PermissionAccessLevel.Write]} · Permissions management{' '}
          {levels[PermissionAccessLevel.PermissionsManagement]}
        </Typography>
        <Typography variant="caption" component="div" color="text.secondary">
          A Deny wins over any Allow from another policy or role. It does not restrict the Admins of the scope where it is given.
        </Typography>
      </Alert>
      {missing.length > 0 && (
        <Alert
          severity="warning"
          sx={{ mb: 2 }}
          action={
            canWrite && (
              <Button size="small" color="inherit" onClick={() => addKeysOnly(missing)}>
                Add these ({missing.length})
              </Button>
            )
          }
        >
          Some permissions here are not much use without: {missing.map(nameOf).join(', ')}.
          <Typography variant="caption" component="div" color="text.secondary">
            This looks at this policy only; a role can hold other policies. You can still save.
          </Typography>
        </Alert>
      )}
      {actionError && (
        <Stack sx={{ mb: 2 }}>
          <ErrorPanel error={actionError.error} title={actionError.title} />
        </Stack>
      )}

      <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', lg: '1fr 1fr' }, gap: 3 }}>
        <Box>
          <Typography variant="h6">Available</Typography>
          {catalog.isError ? (
            <ErrorPanel error={catalog.error} title="Could not load the permissions" />
          ) : (
            <ListTable
              columns={availableColumns}
              rows={catalog.data?.items}
              rowKey={(p) => p.key}
              totalRecords={catalog.data?.totalRecords ?? 0}
              state={catalogView.state}
              onChange={catalogView.change}
              searchLabel="Search name, key or description"
              filters={
                <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', rowGap: 1 }}>
                <TextField
                  select
                  size="small"
                  label="Module"
                  value={catalogState.module ?? ''}
                  onChange={(event) => setFilters({ module: event.target.value || undefined, resource: undefined })}
                  sx={{ minWidth: 160 }}
                >
                  <MenuItem value="">All</MenuItem>
                  {(modules.data ?? []).map((module) => (
                    <MenuItem key={module} value={module}>
                      {module}
                    </MenuItem>
                  ))}
                </TextField>
                <TextField
                  select
                  size="small"
                  label="Resource"
                  value={catalogState.resource ?? ''}
                  onChange={(event) => setFilters({ resource: event.target.value || undefined })}
                  sx={{ minWidth: 150 }}
                >
                  <MenuItem value="">All</MenuItem>
                  {(resources.data ?? []).map((resource) => (
                    <MenuItem key={resource} value={resource}>
                      {resource}
                    </MenuItem>
                  ))}
                </TextField>
                <TextField
                  select
                  size="small"
                  label="Access level"
                  value={catalogState.level === undefined ? '' : String(catalogState.level)}
                  onChange={(event) => setFilters({ level: event.target.value === '' ? undefined : Number(event.target.value) })}
                  sx={{ minWidth: 190 }}
                >
                  <MenuItem value="">All</MenuItem>
                  {Object.entries(LEVEL_LABELS).map(([value, label]) => (
                    <MenuItem key={value} value={value}>
                      {label}
                    </MenuItem>
                  ))}
                </TextField>
                </Stack>
              }
              emptyText="No permissions."
            />
          )}
          {canWrite && (catalog.data?.totalRecords ?? 0) > 0 && (
            <Stack direction="row" spacing={1} sx={{ mt: 1, alignItems: 'center', flexWrap: 'wrap' }}>
              <Button
                size="small"
                disabled={bulkBusy || (catalog.data?.totalRecords ?? 0) > ADD_ALL_LIMIT}
                onClick={() => void addMany(catalogState, 'Could not add the matching permissions')}
              >
                Add all {catalog.data?.totalRecords} matching ›
              </Button>
              {(catalog.data?.totalRecords ?? 0) > ADD_ALL_LIMIT && (
                <Typography variant="caption" color="text.secondary">
                  Narrow the filters: more than {ADD_ALL_LIMIT} match.
                </Typography>
              )}
              {catalogState.module && (
                <>
                  <Typography variant="caption" color="text.secondary">
                    All of {catalogState.module}:
                  </Typography>
                  <Button size="small" variant="outlined" disabled={bulkBusy} onClick={() => void addRollUp('read')}>
                    Read only
                  </Button>
                  <Button size="small" variant="outlined" disabled={bulkBusy} onClick={() => void addRollUp('write')}>
                    Read and write
                  </Button>
                  <Button size="small" variant="outlined" disabled={bulkBusy} onClick={() => void addRollUp('full')}>
                    Full access
                  </Button>
                </>
              )}
            </Stack>
          )}
        </Box>

        <Box>
          <Typography variant="h6">In this policy ({current.size})</Typography>
          <TextField
            size="small"
            label="Search the policy's permissions"
            value={workingQ}
            onChange={(event) => {
              setWorkingQ(event.target.value);
              setWorkingPage(0);
            }}
            sx={{ my: 2, minWidth: 260 }}
          />
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell />
                <TableCell>Name</TableCell>
                <TableCell>Key</TableCell>
                <TableCell>Effect</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {pageRows.length === 0 && (
                <TableRow>
                  <TableCell colSpan={4}>{workingQ ? 'Nothing matches.' : 'No permissions yet: add some from the left.'}</TableCell>
                </TableRow>
              )}
              {pageRows.map((row) => {
                const removed = row.state === 'removed';
                return (
                  <TableRow key={row.key}>
                    <TableCell sx={{ whiteSpace: 'nowrap' }}>
                      {removed ? (
                        <PermissionButton permission={PermissionKeys.PoliciesUpdate} blockedReason={readOnly} size="small" onClick={() => setWs((set) => undoRemoval(set, row.key))}>
                          Undo
                        </PermissionButton>
                      ) : (
                        <PermissionButton
                          permission={PermissionKeys.PoliciesUpdate} blockedReason={readOnly}
                          size="small"
                          color="error"
                          onClick={() => setWs((set) => removeKey(set, row.key))}
                        >
                          ‹ Remove
                        </PermissionButton>
                      )}
                    </TableCell>
                    <TableCell sx={removed ? { textDecoration: 'line-through', color: 'text.disabled' } : undefined}>
                      {row.permission?.name ?? row.key}
                      {row.state === 'added' && <Chip size="small" color="success" variant="outlined" label="new" sx={{ ml: 1 }} />}
                      {removed && <Chip size="small" variant="outlined" label="removed" sx={{ ml: 1 }} />}
                      {!removed && row.effect === PermissionEffect.Allow && (() => {
                        const needs = missingFor(ws, row.key, lookup);
                        return needs.length > 0 ? (
                          <Typography variant="caption" component="div" color="warning.main">
                            Needs:{' '}
                            {needs.map((key, index) => (
                              <Tooltip key={key} title={key}>
                                <span>
                                  {index > 0 && ', '}
                                  {nameOf(key)}
                                </span>
                              </Tooltip>
                            ))}
                            {canWrite && (
                              <Button size="small" sx={{ ml: 1, py: 0 }} onClick={() => addKeysOnly(needs)}>
                                Add these
                              </Button>
                            )}
                          </Typography>
                        ) : null;
                      })()}
                    </TableCell>
                    <TableCell sx={{ fontFamily: 'fontFamilyMono', ...(removed ? { textDecoration: 'line-through', color: 'text.disabled' } : {}) }}>
                      {row.key}
                    </TableCell>
                    <TableCell sx={{ whiteSpace: 'nowrap' }}>
                      <ToggleButtonGroup
                        size="small"
                        exclusive
                        value={row.effect}
                        disabled={!canWrite || removed}
                        aria-label={`Effect of ${row.key}`}
                        onChange={(_, effect: PermissionEffect | null) => {
                          if (effect !== null) {
                            setWs((set) => setEffect(set, row.key, effect));
                          }
                        }}
                      >
                        <ToggleButton value={PermissionEffect.Allow} color="success">
                          Allow
                        </ToggleButton>
                        <ToggleButton value={PermissionEffect.Deny} color="error">
                          Deny
                        </ToggleButton>
                      </ToggleButtonGroup>
                      {row.effect === PermissionEffect.Deny && !removed && (
                        <Chip size="small" color="error" label="Deny" sx={{ ml: 1 }} />
                      )}
                      {row.effectChanged && <Chip size="small" color="warning" variant="outlined" label="changed" sx={{ ml: 1 }} />}
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
          <TablePagination
            component="div"
            count={rows.length}
            page={shownPage}
            rowsPerPage={WORKING_PAGE_SIZE}
            rowsPerPageOptions={[WORKING_PAGE_SIZE]}
            onPageChange={(_, next) => setWorkingPage(next)}
          />
        </Box>
      </Box>

      <PolicyInfoDialog
        key={`info-${editing}`}
        title="Edit policy"
        submitLabel="Save"
        initial={{ name: policy.name, description: policy.description }}
        open={editing}
        busy={actions.update.isPending}
        error={actions.update.error}
        onClose={() => setEditing(false)}
        onSubmit={(request) =>
          actions.update.mutate({ policyId: policy.id, request }, { onSuccess: () => setEditing(false) })
        }
      />

      <ConfirmDialog
        open={deleting}
        title="Delete policy"
        confirmLabel="Delete"
        destructive
        busy={actions.remove.isPending}
        onClose={() => setDeleting(false)}
        onConfirm={() =>
          actions.remove.mutate(
            { policy, leave: () => navigate({ page: 'policies', search: listSearch }) },
            {
              onError: (error) => setActionError({ title: `Could not delete the policy ${policy.name}`, error }),
              onSettled: () => setDeleting(false),
            },
          )
        }
      >
        Delete the policy <strong>{policy.name}</strong>? Only a policy no role uses can be deleted; detach it from its
        roles first.
      </ConfirmDialog>
    </Paper>
  );
}

