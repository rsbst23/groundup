import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { clearCsrfToken } from './csrf';
import { clearInspector } from './inspector';
import { createGroup, deleteDefinition, listDefinitions, listGroupsPage, updateDefinition } from './settingsAdmin';
import { jsonResponse, mockFetch } from './testing';
import type { SettingDefinitionRequest } from './types';

beforeEach(() => {
  clearCsrfToken();
  clearInspector();
});
afterEach(() => vi.unstubAllGlobals());

const page = { items: [], pageNumber: 1, pageSize: 25, totalRecords: 0, totalPages: 0 };

describe('settings admin API', () => {
  it('lists definitions with the sort, search, group and data type', async () => {
    const url =
      '/api/settings/definitions?pageNumber=1&pageSize=25&sortBy=key&searchTerm=demo&filters%5Bgroup%5D=demo&filters%5BdataType%5D=1';
    const fetchMock = mockFetch({ [url]: [() => jsonResponse(200, { success: true, data: page })] });
    await listDefinitions({ page: 1, sort: 'key', q: 'demo', group: 'demo', dataType: 1 });
    expect(fetchMock).toHaveBeenCalledOnce();
  });

  it('sends the data type 0 (text) as a filter', async () => {
    const url = '/api/settings/definitions?pageNumber=1&pageSize=25&filters%5BdataType%5D=0';
    const fetchMock = mockFetch({ [url]: [() => jsonResponse(200, { success: true, data: page })] });
    await listDefinitions({ page: 1, dataType: 0 });
    expect(fetchMock).toHaveBeenCalledOnce();
  });

  it('lists a page of groups', async () => {
    const url = '/api/settings/groups?pageNumber=3&pageSize=25&sortBy=name';
    const fetchMock = mockFetch({ [url]: [() => jsonResponse(200, { success: true, data: page })] });
    await listGroupsPage({ page: 3, sort: 'name' });
    expect(fetchMock).toHaveBeenCalledOnce();
  });

  it('updates a definition with PUT and its body', async () => {
    const request = { key: 'demo.x', displayName: 'X', options: [] } as unknown as SettingDefinitionRequest;
    const fetchMock = mockFetch({
      '/auth/csrf': [() => jsonResponse(200, { token: 'csrf' })],
      '/api/settings/definitions/d1': [() => jsonResponse(200, { success: true, data: {} })],
    });
    await updateDefinition('d1', request);
    const [, init] = fetchMock.mock.calls[1]!;
    expect(init!.method).toBe('PUT');
    expect(JSON.parse(String(init!.body))).toEqual(request);
  });

  it('deletes a definition and creates a group', async () => {
    const fetchMock = mockFetch({
      '/auth/csrf': [() => jsonResponse(200, { token: 'csrf' })],
      '/api/settings/definitions/d1': [() => jsonResponse(200, { success: true, data: null })],
      '/api/settings/groups': [() => jsonResponse(200, { success: true, data: {} })],
    });
    await deleteDefinition('d1');
    await createGroup({ key: 'g', displayName: 'G', description: null, icon: null, displayOrder: 0 });
    expect(fetchMock.mock.calls.map(([, init]) => init?.method)).toEqual(['GET', 'DELETE', 'POST']);
  });
});
