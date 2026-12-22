import type { ListState } from '../features/list/listSearch';
import { eventFilters } from '../features/events/eventFilters';
import { apiFetch } from './client';
import { listPath, type PaginatedData } from './paging';
import { segment } from './query';

/** Where a stored event is (GU-125), as the API's OutboxEventStatus number. */
export const EventStatus = { Waiting: 0, Delivered: 1, Failed: 2 } as const;
export type EventStatus = (typeof EventStatus)[keyof typeof EventStatus];

/** Where one listener's delivery of an event is, as the API's OutboxDeliveryStatus number. */
export const DeliveryStatus = { Waiting: 0, Delivered: 1, Failed: 2, Dismissed: 3 } as const;
export type DeliveryStatus = (typeof DeliveryStatus)[keyof typeof DeliveryStatus];

/** A stored event in the list (GU-125). */
export interface EventDto {
  id: string;
  /** The outbox it is in: the app's or auth's. */
  module: string;
  /** The event type's full name, `GroundUp.Events.EntityUpdatedEvent<ProjectTracker.Api.Dtos.IssueDto>`. */
  type: string;
  tenantId: string | null;
  userId: string | null;
  /** Who caused it, by name at the time (GU-39), or null. */
  userName: string | null;
  correlationId: string | null;
  occurredAt: string;
  recordType: string | null;
  recordId: string | null;
  /** `WEB-12`. */
  recordLabel: string | null;
  status: EventStatus;
  completedAt: string | null;
  /** How many listeners must receive it. */
  listeners: number;
  /** The delivery attempts so far, over all its listeners. */
  attempts: number;
}

/** One listener's delivery of an event. */
export interface DeliveryDto {
  id: string;
  /** The listener's full type name. */
  listener: string;
  status: DeliveryStatus;
  attempts: number;
  nextAttemptAt: string;
  lastError: string | null;
  deliveredAt: string | null;
}

/** An event with its content and deliveries. */
export interface EventDetailDto {
  event: EventDto;
  content: unknown;
  deliveries: DeliveryDto[];
}

/** The events list's page size. */
export const EVENT_PAGE_SIZE = 25;

/**
 * GET /api/events: the stored events the person may read (events.read), newest first unless sorted. Sort:
 * occurredAt, type, status, recordLabel. An organization's events in its scope; every event at the system.
 */
export async function listEvents(state: ListState, signal?: AbortSignal): Promise<PaginatedData<EventDto>> {
  return (await apiFetch<PaginatedData<EventDto>>(listPath('/api/events', state, EVENT_PAGE_SIZE, { filters: eventFilters }), { signal })).data;
}

/** GET /api/events/{id}: one event with its content and each listener's delivery. */
export async function getEvent(id: string, signal?: AbortSignal): Promise<EventDetailDto> {
  return (await apiFetch<EventDetailDto>(`/api/events/${segment(id)}`, { signal })).data;
}

/** POST …/deliveries/{deliveryId}/retry: a failed delivery is tried again now (events.retry). */
export async function retryDelivery(eventId: string, deliveryId: string): Promise<EventDetailDto> {
  return (await apiFetch<EventDetailDto>(`/api/events/${segment(eventId)}/deliveries/${segment(deliveryId)}/retry`, { method: 'POST' })).data;
}

/** POST …/deliveries/{deliveryId}/dismiss: a failed delivery is given up (events.retry). */
export async function dismissDelivery(eventId: string, deliveryId: string): Promise<EventDetailDto> {
  return (await apiFetch<EventDetailDto>(`/api/events/${segment(eventId)}/deliveries/${segment(deliveryId)}/dismiss`, { method: 'POST' })).data;
}

/** The Dev tools' view of the outbox (Development only, GU-125). */
export interface DevEventsDto {
  paused: boolean;
  listeners: { listener: string; displayName: string; failNext: number }[];
}

/** A notice the sample keeps instead of emailing it (Development only): "WEB-12 was assigned to you". */
export interface DevNoticeDto {
  eventId: string;
  userId: string;
  to: string;
  subject: string;
  issueKey: string;
  sentAt: string;
}

/** GET /api/dev/events: whether delivery is paused, and the listeners. 404 outside Development. */
export async function getDevEvents(signal?: AbortSignal): Promise<DevEventsDto> {
  return (await apiFetch<DevEventsDto>('/api/dev/events', { signal })).data;
}

/** POST /api/dev/events/pause or /resume. */
export async function setDeliveryPaused(paused: boolean): Promise<DevEventsDto> {
  return (await apiFetch<DevEventsDto>(`/api/dev/events/${paused ? 'pause' : 'resume'}`, { method: 'POST' })).data;
}

/** POST /api/dev/events/faults: the listener's next `count` deliveries fail on purpose (0 clears). */
export async function setListenerFaults(listener: string, count: number): Promise<DevEventsDto> {
  return (await apiFetch<DevEventsDto>('/api/dev/events/faults', { method: 'POST', body: { listener, count } })).data;
}

/** GET /api/dev/notices: the kept notices, newest first. 404 outside Development. */
export async function listDevNotices(signal?: AbortSignal): Promise<DevNoticeDto[]> {
  return (await apiFetch<DevNoticeDto[]>('/api/dev/notices', { signal })).data ?? [];
}