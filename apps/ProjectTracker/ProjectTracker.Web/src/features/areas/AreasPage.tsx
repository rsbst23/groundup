import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import List from '@mui/material/List';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemText from '@mui/material/ListItemText';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState, type ReactNode } from 'react';
import { applyAccessChanges, revokeAccess } from '../../api/accessGrants';
import { deleteArea, type AreaDto } from '../../api/areas';
import { listAllPolicies } from '../../api/policies';
import type { ResolvedScopeDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { PROJECT_LEVEL } from '../../routing/addresses';
import { AdminLink } from '../../routing/adminLinks';
import { can, missingPermissionText, PermissionKeys, ProjectPermissionKeys } from '../access/permissions';
import { ConfirmDialog } from '../common/ConfirmDialog';
import { issuesKey } from '../issues/issuesQuery';
import { rolesGivenHere, rolesQueryOptions } from '../members/membersQuery';
import { policiesKey } from '../roles/rolesQuery';
import { useSession } from '../session/sessionQuery';
import { settingChainQueryOptions } from '../settings/settingsQuery';
import { useProjectCan } from '../shell/useProjectCan';
import { AreaDialog } from './AreaDialog';
import { grantRows, isDeferred, modeText } from './areaGrants';
import { areaPath, areaRows } from './areaTree';
import { accessGrantsKey, areaGrantsQueryOptions, areasKey, areasQueryOptions, IssueSecuritySettings, pendingChangesQueryOptions } from './areasQuery';
import { GrantDialog } from './GrantDialog';

interface AreasPageProps {
  project: ResolvedScopeDto;
  organization: ResolvedScopeDto;
}

/**
 * Project settings › Areas (GU-40): the project's areas as a tree, and for the selected one who may see its issues: its
 * grants (a role given a policy), its own and those inherited from the areas above it, with Grant and Revoke. Above
 * them the project's mode and when grant changes count; when they wait (Deferred), how many and Apply. Each action is
 * enabled by the permission it needs; the API decides.
 */
export function AreasPage({ project, organization }: AreasPageProps) {
  const projectId = project.scope.scopeId;
  const areas = useQuery(areasQueryOptions(projectId));
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [adding, setAdding] = useState<{ parentId: string | null } | null>(null);
  const canChange = useProjectCan(project, organization, ProjectPermissionKeys.ProjectsUpdate);
  if (areas.isError) {
    return <ErrorPanel error={areas.error} title="Could not load the areas" />;
  }
  const list = areas.data ?? [];
  const selected = list.find((area) => area.id === selectedId) ?? null;
  return (
    <Stack spacing={3}>
      <Typography variant="h5" component="h2">
        Areas of {project.scope.name}
      </Typography>
      <SecuritySection project={project} organization={organization} />
      <Box sx={{ display: 'flex', gap: 2, alignItems: 'flex-start', flexDirection: { xs: 'column', md: 'row' } }}>
        <Paper component="section" aria-label="Areas" sx={{ p: 2, width: { xs: '100%', md: 320 }, flexShrink: 0 }}>
          <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', mb: 1 }}>
            <Typography variant="h6" component="h3">
              Areas
            </Typography>
            <PermissionAction allowed={canChange} permission={ProjectPermissionKeys.ProjectsUpdate}>
              <Button size="small" variant="contained" disabled={!canChange} onClick={() => setAdding({ parentId: null })}>
                Add area
              </Button>
            </PermissionAction>
          </Stack>
          {areas.isSuccess && list.length === 0 && (
            <Typography variant="body2" color="text.secondary">
              No areas yet. Issues without an area are seen by everyone who may read the project&apos;s issues.
            </Typography>
          )}
          <List dense aria-label="Area tree">
            {areaRows(list).map((row) => (
              <ListItemButton
                key={row.area.id}
                selected={row.area.id === selectedId}
                onClick={() => setSelectedId(row.area.id)}
                sx={{ pl: 1 + row.depth * 2.5 }}
              >
                <ListItemText primary={row.area.name} />
              </ListItemButton>
            ))}
          </List>
        </Paper>
        <Box sx={{ flex: 1, minWidth: 0, width: '100%' }}>
          {selected ? (
            <AreaPanel
              key={selected.id}
              area={selected}
              areas={list}
              project={project}
              organization={organization}
              canChange={canChange}
              onAddInside={() => setAdding({ parentId: selected.id })}
              onDeleted={() => setSelectedId(null)}
            />
          ) : (
            list.length > 0 && (
              <Typography color="text.secondary" sx={{ p: 2 }}>
                Choose an area to see who can see its issues.
              </Typography>
            )
          )}
        </Box>
      </Box>
      {adding && (
        <AreaDialog
          projectId={projectId}
          areas={list}
          parentId={adding.parentId}
          onClose={() => setAdding(null)}
          onSaved={(area) => {
            setAdding(null);
            setSelectedId(area.id);
          }}
        />
      )}
    </Stack>
  );
}

/** A button the person may not use, with the permission it needs as its tooltip. */
function PermissionAction({ allowed, permission, children }: { allowed: boolean; permission: string; children: ReactNode }) {
  return allowed ? (
    children
  ) : (
    <Tooltip title={missingPermissionText(permission)}>
      <span>{children}</span>
    </Tooltip>
  );
}

/** The project's mode and recompute (its settings), and the waiting changes with Apply when they are Deferred. */
function SecuritySection({ project, organization }: AreasPageProps) {
  const queryClient = useQueryClient();
  const mode = useQuery(settingChainQueryOptions(IssueSecuritySettings.Mode));
  const recompute = useQuery(settingChainQueryOptions(IssueSecuritySettings.Recompute));
  const deferred = isDeferred(recompute.data?.chain.at(-1)?.effectiveValue);
  const canRead = useProjectCan(project, organization, PermissionKeys.SecurityGrantsRead);
  const canApply = useProjectCan(project, organization, PermissionKeys.SecurityGrantsApply);
  const pending = useQuery(pendingChangesQueryOptions(project.scope.scopeId, deferred && canRead));
  const apply = useMutation({
    mutationFn: () => applyAccessChanges({ levelKey: PROJECT_LEVEL, scopeId: project.scope.scopeId }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: accessGrantsKey }),
  });
  const waiting = pending.data?.length ?? 0;
  const applying = pending.data?.some((change) => change.status === 1) ?? false;
  return (
    <Paper component="section" aria-label="Who can see issues" sx={{ p: 3 }}>
      <Stack spacing={1}>
        <Typography variant="h6" component="h3">
          Who can see issues
        </Typography>
        <Typography variant="body2">{modeText(mode.data?.chain.at(-1)?.effectiveValue)}</Typography>
        <Typography variant="body2">
          {deferred ? 'Grant changes count when they are applied.' : 'Grant changes count at once.'}{' '}
          <AdminLink page={`settings/${IssueSecuritySettings.Mode}`}>Change the mode</AdminLink>
          {' · '}
          <AdminLink page={`settings/${IssueSecuritySettings.Recompute}`}>Change when changes count</AdminLink>
        </Typography>
        {deferred && canRead && (
          <Stack direction="row" spacing={2} sx={{ alignItems: 'center', pt: 1 }}>
            <Typography variant="body2" aria-label="Waiting changes">
              {applying ? 'Applying…' : waiting === 0 ? 'No changes waiting.' : `${waiting} ${waiting === 1 ? 'change' : 'changes'} waiting.`}
            </Typography>
            <PermissionAction allowed={canApply} permission={PermissionKeys.SecurityGrantsApply}>
              <Button size="small" variant="outlined" disabled={!canApply || waiting === 0 || applying} loading={apply.isPending} onClick={() => apply.mutate()}>
                Apply
              </Button>
            </PermissionAction>
          </Stack>
        )}
        {apply.isError && <ErrorPanel error={apply.error} title="Could not apply the changes" />}
      </Stack>
    </Paper>
  );
}

interface AreaPanelProps {
  area: AreaDto;
  areas: readonly AreaDto[];
  project: ResolvedScopeDto;
  organization: ResolvedScopeDto;
  canChange: boolean;
  onAddInside: () => void;
  onDeleted: () => void;
}

/** The selected area: change and delete it, and its grants. */
function AreaPanel({ area, areas, project, organization, canChange, onAddInside, onDeleted }: AreaPanelProps) {
  const queryClient = useQueryClient();
  const { me } = useSession();
  const [editing, setEditing] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const [granting, setGranting] = useState(false);
  const canRead = useProjectCan(project, organization, PermissionKeys.SecurityGrantsRead);
  const canGrant = useProjectCan(project, organization, PermissionKeys.SecurityGrantsCreate);
  const canRevoke = useProjectCan(project, organization, PermissionKeys.SecurityGrantsDelete);
  const grants = useQuery(areaGrantsQueryOptions(area.id, canRead));
  const canReadRoles = can(me, PermissionKeys.RolesRead);
  const roles = useQuery(rolesQueryOptions(me?.tenantId ?? '', canReadRoles && Boolean(me?.tenantId)));
  const policies = useQuery({
    queryKey: [...policiesKey, me?.tenantId ?? '', 'all'] as const,
    queryFn: ({ signal }) => listAllPolicies(signal),
    enabled: can(me, PermissionKeys.PoliciesRead),
  });
  const recompute = useQuery(settingChainQueryOptions(IssueSecuritySettings.Recompute));
  const deferred = isDeferred(recompute.data?.chain.at(-1)?.effectiveValue);
  const remove = useMutation({
    mutationFn: () => deleteArea(project.scope.scopeId, area.id),
    onSuccess: async () => {
      setDeleting(false);
      onDeleted();
      await queryClient.invalidateQueries({ queryKey: areasKey });
    },
  });
  const revoke = useMutation({
    mutationFn: (grantId: string) => revokeAccess(grantId),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: accessGrantsKey });
      await queryClient.invalidateQueries({ queryKey: areasKey });
      await queryClient.invalidateQueries({ queryKey: issuesKey });
    },
  });
  const roleNames = new Map((roles.data ?? []).map((role) => [role.id, role.name]));
  const policyNames = new Map((policies.data ?? []).map((policy) => [policy.id, policy.name]));
  const rows = grantRows(grants.data ?? [], areas, roleNames, policyNames);
  return (
    <Paper component="section" aria-label={`Area ${area.name}`} sx={{ p: 3 }}>
      <Stack spacing={2}>
        <Stack direction="row" spacing={1} useFlexGap sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
          <Box sx={{ flexGrow: 1 }}>
            <Typography variant="h6" component="h3">
              {area.name}
            </Typography>
            <Typography variant="body2" color="text.secondary">
              {areaPath(areas, area.id)}
            </Typography>
          </Box>
          <PermissionAction allowed={canChange} permission={ProjectPermissionKeys.ProjectsUpdate}>
            <Button size="small" disabled={!canChange} onClick={onAddInside}>
              Add inside
            </Button>
          </PermissionAction>
          <PermissionAction allowed={canChange} permission={ProjectPermissionKeys.ProjectsUpdate}>
            <Button size="small" disabled={!canChange} onClick={() => setEditing(true)}>
              Rename or move…
            </Button>
          </PermissionAction>
          <PermissionAction allowed={canChange} permission={ProjectPermissionKeys.ProjectsUpdate}>
            <Button size="small" color="error" disabled={!canChange} onClick={() => setDeleting(true)}>
              Delete…
            </Button>
          </PermissionAction>
        </Stack>
        <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center' }}>
          <Typography variant="subtitle1" component="h4">
            Grants
          </Typography>
          <PermissionAction allowed={canGrant} permission={PermissionKeys.SecurityGrantsCreate}>
            <Button size="small" variant="contained" disabled={!canGrant || !roles.isSuccess || !policies.isSuccess} onClick={() => setGranting(true)}>
              Grant…
            </Button>
          </PermissionAction>
        </Stack>
        {!canRead ? (
          <Alert severity="info">{missingPermissionText(PermissionKeys.SecurityGrantsRead)} to see the grants.</Alert>
        ) : grants.isError ? (
          <ErrorPanel error={grants.error} title="Could not load the grants" />
        ) : (
          <Table size="small" aria-label="Grants">
            <TableHead>
              <TableRow>
                <TableCell>Role</TableCell>
                <TableCell>Policy</TableCell>
                <TableCell>From</TableCell>
                <TableCell />
              </TableRow>
            </TableHead>
            <TableBody>
              {grants.isSuccess && rows.length === 0 && (
                <TableRow>
                  <TableCell colSpan={4}>No grants: in Explicit mode only issues without an area are seen.</TableCell>
                </TableRow>
              )}
              {rows.map((row) => (
                <TableRow key={row.id}>
                  <TableCell>{row.role}</TableCell>
                  <TableCell>{row.policy}</TableCell>
                  <TableCell>{row.from}</TableCell>
                  <TableCell align="right">
                    {!row.inherited && (
                      <PermissionAction allowed={canRevoke} permission={PermissionKeys.SecurityGrantsDelete}>
                        <Button
                          size="small"
                          color="error"
                          disabled={!canRevoke || revoke.isPending}
                          aria-label={`Revoke ${row.policy} from ${row.role}`}
                          onClick={() => revoke.mutate(row.id)}
                        >
                          Revoke
                        </Button>
                      </PermissionAction>
                    )}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
        {revoke.isError && <ErrorPanel error={revoke.error} title="Could not revoke the grant" />}
      </Stack>
      {editing && (
        <AreaDialog projectId={project.scope.scopeId} areas={areas} area={area} onClose={() => setEditing(false)} onSaved={() => setEditing(false)} />
      )}
      {granting && (
        <GrantDialog
          area={area}
          roles={rolesGivenHere(roles.data ?? [], PROJECT_LEVEL)}
          policies={policies.data ?? []}
          deferred={deferred}
          onClose={() => setGranting(false)}
        />
      )}
      <ConfirmDialog
        open={deleting}
        title={`Delete ${area.name}?`}
        confirmLabel="Delete"
        destructive
        busy={remove.isPending}
        onConfirm={() => remove.mutate()}
        onClose={() => {
          remove.reset();
          setDeleting(false);
        }}
      >
        <Typography>{area.name} and its grants are removed. An area with issues or areas inside it cannot be deleted.</Typography>
        {remove.isError && (
          <Box sx={{ mt: 2 }}>
            <ErrorPanel error={remove.error} title={`Could not delete ${area.name}`} />
          </Box>
        )}
      </ConfirmDialog>
    </Paper>
  );
}
