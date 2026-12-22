import { afterEach, describe, expect, it, vi } from 'vitest';
import { listEvents, retryDelivery, setListenerFaults } from '../../api/events';
import { clearCsrfToken } from '../../api/csrf';
import { jsonResponse, mockFetch } from '../../api/testing';
import { listSearchSchemaFor, toListState } from '../list/listSearch';
import { eventFilters } from './eventFilters';
import { eventStatusLabel, eventTypeLabel, listenerLabel } from './eventLabels';

afterEach(() => {
  vi.unstubAllGlobals();
  clearCsrfToken();
});

const ok = <T>(data: T) => () => jsonResponse(200, { data, success: true, message: 'Success', statusCode: 200 });
const page = { items: [], pageNumber: 1, pageSize: 25, totalRecords: 0, totalPages: 0 };

describe('event labels (GU-125)', () => {
  it('names an entity event by its record and what happened', () => {
    expect(eventTypeLabel('GroundUp.Events.EntityUpdatedEvent<ProjectTracker.Api.Dtos.IssueDto>')).toBe('Issue updated');
    expect(eventTypeLabel('GroundUp.Events.EntityCreatedEvent<GroundUp.Auth.Core.Dtos.PolicyPermissionDto>')).toBe('PolicyPermission created');
    expect(eventTypeLabel('GroundUp.Events.EntityDeletedEvent<Widget>')).toBe('Widget deleted');
  });

  it('names another event and a listener by their type without the namespace', () => {
    expect(eventTypeLabel('GroundUp.Events.SettingChangedEvent')).toBe('SettingChangedEvent');
    expect(eventTypeLabel('My.App.Shipped<My.App.Box>')).toBe('Shipped');
    expect(listenerLabel('ProjectTracker.Api.Dev.IssueAssignedNotice')).toBe('IssueAssignedNotice');
    expect(listenerLabel('My.Tests.Outer+Inner')).toBe('Inner');
  });

  it('names the statuses', () => {
    expect([0, 1, 2].map(eventStatusLabel)).toEqual(['Waiting', 'Delivered', 'Failed']);
  });
});

describe('the events list (GU-125)', () => {
  it('keeps its filters in the address and sends them as FilterParams', async () => {
    const search = listSearchSchemaFor(eventFilters).parse({ status: '2', record: 'web', type: 'Issue' });
    const state = toListState(search, eventFilters);
    const mock = mockFetch({
      '/api/events?pageNumber=1&pageSize=25&containsFilters%5Btype%5D=Issue&containsFilters%5BrecordLabel%5D=web&multiValueFilters%5Bstatus%5D=2': [ok(page)],
    });

    await listEvents(state);

    expect(state.filters).toEqual({ type: 'Issue', record: 'web', status: ['2'] });
    expect(mock).toHaveBeenCalledOnce();
  });

  it('retries a delivery and sets a listener fault with POSTs', async () => {
    const mock = mockFetch({
      '/auth/csrf': [() => jsonResponse(200, { token: 'csrf-1' })],
      '/api/events/e1/deliveries/d1/retry': [ok({ event: {}, content: {}, deliveries: [] })],
      '/api/dev/events/faults': [ok({ paused: false, listeners: [] })],
    });

    await retryDelivery('e1', 'd1');
    await setListenerFaults('My.Listener', 2);

    const calls = mock.mock.calls.filter((c) => String(c[0]) !== '/auth/csrf');
    expect(calls.map((c) => (c[1] as RequestInit).method)).toEqual(['POST', 'POST']);
    expect(JSON.parse(String((calls[1]![1] as RequestInit).body))).toEqual({ listener: 'My.Listener', count: 2 });
  });
});