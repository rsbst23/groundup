import { X } from 'lucide-react';
import Box from '@mui/material/Box';
import IconButton from '@mui/material/IconButton';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { listAudit, type AuditEntryDto } from '../../api/audit';
import { ErrorPanel } from '../../components/ErrorPanel';
import { useAdminNavigate, usePageSearch } from '../../routing/adminPaths';
import { PermissionKeys } from '../access/permissions';
import { RequirePermission } from '../access/RequirePermission';
import { formatDateTime } from '../common/dates';
import type { ListSearch } from '../list/listSearch';
import { ListTable, type ListColumn } from '../list/ListTable';
import { useListView, usePageBack } from '../list/useListView';
import { useSession } from '../session/sessionQuery';
import { auditFilters } from './auditFilters';
import { auditActionLabel, auditSummary, auditWho } from './auditLabels';
import { iconSize } from '../../theme/tokens';

/** How often the open log reloads: entries arrive as events are delivered. */
const AUDIT_REFRESH_MS = 2000;

/**
 * The audit log (GU-39): who changed what and when, with the old and new values, and the actions the app records (a
 * project's key change). An organization's admins see its entries; at the system, every entry. An entry keeps the
 * record's label as it was then (`WS-1` before the key became `WEB`). A row opens the entry beside the list.
 */
export function AuditPage() {
  return (
    <RequirePermission permission={PermissionKeys.AuditRead}>
      <AuditList />
    </RequirePermission>
  );
}

function AuditList() {
  const { me, currentTenant } = useSession();
  const navigate = useAdminNavigate();
  const view = useListView(usePageSearch<ListSearch>(), (search, replace) => void navigate({ search, replace }), auditFilters);
  const scope = me?.tenantId ?? 'system';
  const entries = useQuery({
    queryKey: ['audit', scope, view.state] as const,
    queryFn: ({ signal }) => listAudit(view.state, signal),
    placeholderData: keepPreviousData,
    refetchInterval: AUDIT_REFRESH_MS,
  });
  usePageBack(entries.data, entries.isPlaceholderData, view);
  const [selected, setSelected] = useState<AuditEntryDto | null>(null);

  const columns: ListColumn<AuditEntryDto>[] = [
    { label: 'When', sortField: 'occurredAt', filter: 'when', render: (e) => formatDateTime(e.occurredAt) },
    { label: 'Who', sortField: 'userName', filter: 'who', render: (e) => auditWho(e) },
    { label: 'Action', sortField: 'action', filter: 'action', render: (e) => auditActionLabel(e.action) },
    { label: 'Record', sortField: 'recordLabel', filter: 'record', render: (e) => [e.recordType, e.recordLabel].filter(Boolean).join(' ') },
    { label: 'Details', render: (e) => auditSummary(e) },
  ];

  return (
    <Box sx={{ display: 'flex', alignItems: 'flex-start', gap: selected ? 2 : 0 }}>
      <Paper
        component="section"
        aria-label="Audit log"
        sx={{ p: 3, flex: 1, minWidth: 0, display: { xs: selected ? 'none' : 'block', lg: 'block' }, overflowX: 'auto' }}
      >
        <Typography variant="h5">Audit log{currentTenant ? ` of ${currentTenant.name}` : ''}</Typography>
        <Typography color="text.secondary" gutterBottom>
          Who changed what and when, with the values before and after. An entry keeps the record's label as it was then.
        </Typography>
        {entries.isError ? (
          <ErrorPanel error={entries.error} title="Could not load the audit log" />
        ) : (
          <ListTable
            columns={columns}
            rows={entries.data?.items}
            rowKey={(e) => e.id}
            totalRecords={entries.data?.totalRecords ?? 0}
            state={view.state}
            onChange={view.change}
            searchLabel="Search record, who or details"
            columnFilters={auditFilters}
            pageSize={entries.data?.pageSize}
            emptyText="No entries yet."
            onRowClick={setSelected}
            selectedKey={selected?.id ?? null}
          />
        )}
      </Paper>
      {selected && (
        <Paper component="section" aria-label="Audit entry" sx={{ p: 3, width: { xs: '100%', lg: '40%' }, flexShrink: 0 }}>
          <Stack spacing={2}>
            <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'flex-start' }}>
              <Box>
                <Typography variant="h6" component="h3">
                  {auditActionLabel(selected.action)} {[selected.recordType, selected.recordLabel].filter(Boolean).join(' ')}
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  {formatDateTime(selected.occurredAt)} by {auditWho(selected)}
                </Typography>
              </Box>
              <Tooltip title="Close">
                <IconButton aria-label="Close the entry" onClick={() => setSelected(null)}>
                  <X size={iconSize.toolbar} />
                </IconButton>
              </Tooltip>
            </Stack>
            {selected.description && <Typography>{selected.description}</Typography>}
            {selected.values !== null && selected.values !== undefined && (
              <Box
                component="pre"
                aria-label="Values"
                sx={{ m: 0, p: 1.5, bgcolor: 'background.subtle', borderRadius: 1, typography: 'caption', fontFamily: 'fontFamilyMono', overflowX: 'auto', maxHeight: 420 }}
              >
                {JSON.stringify(selected.values, null, 2)}
              </Box>
            )}
            <Typography variant="caption" color="text.secondary">
              Correlation ID {selected.correlationId ?? 'none'}
            </Typography>
          </Stack>
        </Paper>
      )}
    </Box>
  );
}