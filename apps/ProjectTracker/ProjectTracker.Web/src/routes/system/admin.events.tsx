import { createFileRoute } from '@tanstack/react-router';
import { EventsPage } from '../../features/events/EventsPage';
import { eventFilters } from '../../features/events/eventFilters';
import { listSearchSchemaFor } from '../../features/list/listSearch';

/** Every event, for System Admins (GU-125). */
export const Route = createFileRoute('/system/admin/events')({
  validateSearch: listSearchSchemaFor(eventFilters),
  component: EventsPage,
});