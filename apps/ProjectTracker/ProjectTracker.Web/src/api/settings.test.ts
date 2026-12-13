import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { clearCsrfToken } from './csrf';
import { clearInspector } from './inspector';
import { listSettingChildren, listSettings, setSetting } from './settings';
import { jsonResponse, mockFetch } from './testing';

beforeEach(() => {
  clearCsrfToken();
  clearInspector();
});
afterEach(() => vi.unstubAllGlobals());

const page = { items: [], pageNumber: 1, pageSize: 25, totalRecords: 0, totalPages: 0 };

describe('settings API', () => {
  it('lists a page with the sort, search and group filter', async () => {
    const url = '/api/settings?pageNumber=2&pageSize=25&sortBy=name+desc&searchTerm=count&filters%5Bgroup%5D=demo';
    const fetchMock = mockFetch({ [url]: [() => jsonResponse(200, { success: true, data: page })] });

    await listSettings({ page: 2, sort: 'name desc', q: ' count ', group: 'demo' });

    expect(fetchMock).toHaveBeenCalledOnce();
  });

  it('lists children with the parent, the level and overrides only', async () => {
    const url = '/api/settings/demo.count/values/children?parentLevel=tenant&parentScopeId=t1&level=workspace&pageNumber=1&pageSize=25&overridesOnly=true';
    const fetchMock = mockFetch({ [url]: [() => jsonResponse(200, { success: true, data: page })] });

    await listSettingChildren('demo.count', { levelKey: 'tenant', scopeId: 't1' }, 'workspace', { page: 1, overridesOnly: true });

    expect(fetchMock).toHaveBeenCalledOnce();
  });

  it('sets a value with its level and scope', async () => {
    const fetchMock = mockFetch({
      '/auth/csrf': [() => jsonResponse(200, { token: 'csrf' })],
      '/api/settings/demo.count': [() => jsonResponse(200, { success: true, data: null })],
    });

    await setSetting('demo.count', '', 'l1', 's1');

    expect(JSON.parse(String(fetchMock.mock.calls[1]![1]!.body))).toEqual({ value: '', levelId: 'l1', scopeId: 's1' });
  });
});