import { createFileRoute } from '@tanstack/react-router';
import { EventsPage } from '../../features/events/EventsPage';
import { eventFilters } from '../../features/events/eventFilters';
import { listSearchSchemaFor } from '../../features/list/listSearch';

/** An organization's events (GU-125). */
export const Route = createFileRoute('/$org/admin/events')({
  validateSearch: listSearchSchemaFor(eventFilters),
  component: EventsPage,
});