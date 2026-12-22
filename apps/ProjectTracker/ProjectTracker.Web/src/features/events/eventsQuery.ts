import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import { getDevEvents, getEvent, listDevNotices, listEvents } from '../../api/events';
import type { ListState } from '../list/listSearch';

/** Every events query (GU-125). */
export const eventsKey = ['events'] as const;

/** How often an open Events page reloads: events arrive and are delivered in the background. */
export const EVENTS_REFRESH_MS = 2000;

/** One view of the events list; `scope` is the organization or `system`, so each has its own cache. */
export function eventsQueryOptions(scope: string, state: ListState) {
  return queryOptions({
    queryKey: [...eventsKey, scope, 'list', state] as const,
    queryFn: ({ signal }) => listEvents(state, signal),
    placeholderData: keepPreviousData,
    refetchInterval: EVENTS_REFRESH_MS,
  });
}

/** One event with its deliveries. */
export function eventQueryOptions(id: string) {
  return queryOptions({
    queryKey: [...eventsKey, 'one', id] as const,
    queryFn: ({ signal }) => getEvent(id, signal),
    refetchInterval: EVENTS_REFRESH_MS,
  });
}

/** The Dev tools' state (Development only). */
export const devEventsQueryOptions = queryOptions({
  queryKey: ['dev-events'] as const,
  queryFn: ({ signal }) => getDevEvents(signal),
  retry: false,
});

/** The kept notices (Development only). */
export const devNoticesQueryOptions = queryOptions({
  queryKey: ['dev-notices'] as const,
  queryFn: ({ signal }) => listDevNotices(signal),
  retry: false,
});