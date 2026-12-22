import Box from '@mui/material/Box';
import Chip from '@mui/material/Chip';
import Paper from '@mui/material/Paper';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useMemo, useState } from 'react';
import { EventStatus, type EventDto } from '../../api/events';
import { listScopePeopleByIds } from '../../api/issues';
import { ErrorPanel } from '../../components/ErrorPanel';
import { useAdminNavigate, usePageSearch } from '../../routing/adminPaths';
import { PermissionKeys } from '../access/permissions';
import { RequirePermission } from '../access/RequirePermission';
import { formatDateTime } from '../common/dates';
import type { ListSearch } from '../list/listSearch';
import { ListTable, type ListColumn } from '../list/ListTable';
import { useListView, usePageBack } from '../list/useListView';
import { useSession } from '../session/sessionQuery';
import { DevEventsPanel } from './DevEventsPanel';
import { EventDetail } from './EventDetail';
import { eventFilters } from './eventFilters';
import { eventStatusLabel, eventTypeLabel } from './eventLabels';
import { eventsQueryOptions } from './eventsQuery';

const statusColor = (status: number) => (status === EventStatus.Delivered ? 'success' : status === EventStatus.Failed ? 'error' : 'warning');

/**
 * The events (GU-125): what happened in the app and whether everything that responds to it has received it. An
 * organization's admins see its events; at the system, every event. The list reloads every two seconds, as events are
 * delivered in the background. A row opens the event beside the list. In Development, the Dev tools pause delivery
 * and make a listener fail.
 */
export function EventsPage() {
  return (
    <RequirePermission permission={PermissionKeys.EventsRead}>
      <EventsList />
    </RequirePermission>
  );
}

function EventsList() {
  const { me, currentTenant } = useSession();
  const navigate = useAdminNavigate();
  const view = useListView(usePageSearch<ListSearch>(), (search, replace) => void navigate({ search, replace }), eventFilters);
  const scope = me?.tenantId ?? 'system';
  const events = useQuery(eventsQueryOptions(scope, view.state));
  usePageBack(events.data, events.isPlaceholderData, view);
  const [selected, setSelected] = useState<string | null>(null);

  // Who, by name: the organization's members (someone else, or the system, as their id or "System")
  const userIds = useMemo(
    () => [...new Set((events.data?.items ?? []).map((e) => e.userId).filter((id): id is string => id !== null))].sort(),
    [events.data],
  );
  const tenantId = me?.tenantId ?? null;
  const people = useQuery({
    queryKey: ['event-people', tenantId, userIds] as const,
    queryFn: ({ signal }) => listScopePeopleByIds({ levelKey: 'tenant', scopeId: tenantId! }, userIds, signal),
    enabled: tenantId !== null && userIds.length > 0,
  });
  const who = (userId: string | null) =>
    userId === null ? 'System' : (people.data?.find((p) => p.userId === userId)?.displayName ?? `user ${userId.slice(0, 8)}`);

  const columns: ListColumn<EventDto>[] = [
    { label: 'When', sortField: 'occurredAt', filter: 'when', render: (e) => formatDateTime(e.occurredAt) },
    { label: 'Event', sortField: 'type', filter: 'type', render: (e) => eventTypeLabel(e.type) },
    { label: 'Record', sortField: 'recordLabel', filter: 'record', render: (e) => e.recordLabel ?? e.recordType ?? '' },
    { label: 'Who', render: (e) => who(e.userId) },
    {
      label: 'Status',
      sortField: 'status',
      filter: 'status',
      render: (e) => <Chip size="small" variant="outlined" color={statusColor(e.status)} label={eventStatusLabel(e.status)} />,
    },
    { label: 'Attempts', align: 'right', render: (e) => (e.listeners === 0 ? '' : String(e.attempts)) },
  ];
  const selectedEvent = events.data?.items.find((e) => e.id === selected);

  return (
    <Box sx={{ display: 'flex', alignItems: 'flex-start', gap: selected ? 2 : 0 }}>
      <Paper
        component="section"
        aria-label="Events"
        sx={{ p: 3, flex: 1, minWidth: 0, display: { xs: selected ? 'none' : 'block', lg: 'block' }, overflowX: 'auto' }}
      >
        <Typography variant="h5">Events{currentTenant ? ` in ${currentTenant.name}` : ''}</Typography>
        <Typography color="text.secondary" gutterBottom>
          What happened, and whether everything that responds to it has received it. Delivered events are kept 30 days.
        </Typography>
        {import.meta.env.DEV && <DevEventsPanel />}
        {events.isError ? (
          <ErrorPanel error={events.error} title="Could not load the events" />
        ) : (
          <ListTable
            columns={columns}
            rows={events.data?.items}
            rowKey={(e) => e.id}
            totalRecords={events.data?.totalRecords ?? 0}
            state={view.state}
            onChange={view.change}
            searchLabel="Search event or record"
            columnFilters={eventFilters}
            pageSize={events.data?.pageSize}
            emptyText="No events yet."
            onRowClick={(e) => setSelected(e.id)}
            selectedKey={selected}
          />
        )}
      </Paper>
      {selected && (
        <Paper component="section" aria-label="Event" sx={{ p: 3, width: { xs: '100%', lg: '45%' }, flexShrink: 0 }}>
          <EventDetail
            key={selected}
            eventId={selected}
            who={selectedEvent ? who(selectedEvent.userId) : ''}
            onClose={() => setSelected(null)}
          />
        </Paper>
      )}
    </Box>
  );
}