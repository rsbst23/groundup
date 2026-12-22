import type { ListFilter } from '../list/listFilters';
import { eventStatusOptions } from './eventLabels';

/** The Events list's column filters (GU-125): the event's type and record (contains), its status, and when. */
export const eventFilters = [
  { kind: 'contains', param: 'type', field: 'type', label: 'Event' },
  { kind: 'contains', param: 'record', field: 'recordLabel', label: 'Record' },
  { kind: 'values', param: 'status', field: 'status', label: 'Status', options: eventStatusOptions },
  { kind: 'range', param: 'when', field: 'occurredAt', label: 'When', type: 'timestamp' },
] as const satisfies readonly ListFilter[];