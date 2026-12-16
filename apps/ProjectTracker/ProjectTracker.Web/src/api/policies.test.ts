import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { policiesListSearch, policyEditorSearchSchema, toCatalogSearch, toCatalogState } from '../features/policies/policySearch';
import {
  addKey,
  addKeys,
  changes,
  currentKeys,
  effectCounts,
  effectOf,
  isDirty,
  removeKey,
  setEffect,
  startWorkingSet,
  toRequest,
  undoRemoval,
  workingRows,
} from '../features/policies/workingSet';
import { clearCsrfToken } from './csrf';
import { clearInspector } from './inspector';
import {
  createPolicy,
  deletePolicy,
  getPermissionModules,
  getPolicy,
  listPermissionCatalog,
  listPolicyPage,
  setPolicyPermissions,
  updatePolicy,
} from './policies';
import { jsonResponse, mockFetch } from './testing';
import { PermissionAccessLevel, PermissionEffect, type PolicyDetailDto } from './types';

beforeEach(() => {
  clearCsrfToken();
  clearInspector();
});
afterEach(() => vi.unstubAllGlobals());

const csrf = () => jsonResponse(200, { token: 'csrf-1' });
const ok = <T>(data: T, statusCode = 200) => () => jsonResponse(statusCode, { data, success: true, message: 'Success', statusCode });
const done = () => jsonResponse(200, { success: true, statusCode: 200, message: 'Success' });
const page = <T>(items: T[]) => ({ items, pageNumber: 1, pageSize: 25, totalRecords: items.length, totalPages: 1 });

const permission = (key: string) => ({
  id: key,
  key,
  name: key,
  description: null,
  module: key.split('.')[0]!,
  resource: key.split('.').length > 2 ? key.split('.')[1]! : key.split('.')[0]!,
  accessLevel: PermissionAccessLevel.Read,
  requires: [],
  effect: PermissionEffect.Allow,
});
const detail = (overrides: Partial<PolicyDetailDto> = {}): PolicyDetailDto => ({
  id: 'p1',
  name: 'Basics',
  description: null,
  permissions: [permission('auth.members.read')],
  roles: [],
  ...overrides,
});

function callsTo(mock: ReturnType<typeof mockFetch>, url: string) {
  return mock.mock.calls.filter((c) => String(c[0]) === url).map((c) => c[1] as RequestInit);
}

describe('policies API', () => {
  it('lists a view of the policies table', async () => {
    const policy = { id: 'p1', name: 'Basics', description: null, permissionKeys: [], roleCount: 2 };
    mockFetch({ '/api/policies?pageNumber=1&pageSize=25&sortBy=roleCount+desc&searchTerm=bas': [ok(page([policy]))] });

    const result = await listPolicyPage({ page: 1, sort: 'roleCount desc', q: 'bas' });

    expect(result.items).toEqual([policy]);
  });

  it('reads, creates, updates, sets permissions and deletes', async () => {
    const mock = mockFetch({
      '/api/policies/p%2F1': [ok(detail()), ok(detail({ name: 'B' })), done],
      '/auth/csrf': [csrf],
      '/api/policies': [ok(detail(), 201)],
      '/api/policies/p%2F1/permissions': [ok(detail())],
    });

    expect((await getPolicy('p/1')).name).toBe('Basics');
    await createPolicy({ name: 'Basics', description: null });
    await updatePolicy('p/1', { name: 'B', description: 'x' });
    await setPolicyPermissions('p/1', ['a.read', 'b.read']);
    await deletePolicy('p/1');

    expect(callsTo(mock, '/api/policies')[0]!.body).toBe('{"name":"Basics","description":null}');
    expect(callsTo(mock, '/api/policies/p%2F1').map((c) => c.method ?? 'GET')).toEqual(['GET', 'PUT', 'DELETE']);
    const set = callsTo(mock, '/api/policies/p%2F1/permissions')[0]!;
    expect(set.method).toBe('PUT');
    expect(set.body).toBe('{"permissionKeys":["a.read","b.read"],"deniedPermissionKeys":[]}');
  });

  it('sends the denied keys (GU-103)', async () => {
    const mock = mockFetch({ '/auth/csrf': [csrf], '/api/policies/p1/permissions': [ok(detail())] });

    await setPolicyPermissions('p1', ['a.read'], ['b.write']);

    expect(callsTo(mock, '/api/policies/p1/permissions')[0]!.body).toBe('{"permissionKeys":["a.read"],"deniedPermissionKeys":["b.write"]}');
  });

  it('lists a view of the catalogue, with the module filter', async () => {
    mockFetch({
      '/api/permissions?pageNumber=2&pageSize=25&sortBy=key&searchTerm=read&filters%5Bmodule%5D=auth': [ok(page([permission('auth.members.read')]))],
      '/api/permissions?pageNumber=1&pageSize=25': [ok(page([]))],
    });

    expect((await listPermissionCatalog({ page: 2, sort: 'key', q: 'read', module: 'auth' })).items).toHaveLength(1);
    expect((await listPermissionCatalog({ page: 1 })).items).toEqual([]);
  });

  it('reads the modules', async () => {
    mockFetch({ '/api/permissions/modules': [ok(['auth', 'settings'])] });

    await expect(getPermissionModules()).resolves.toEqual(['auth', 'settings']);
  });
});

describe('working set', () => {
  const saved = startWorkingSet(['a', 'b']);

  it('starts clean', () => {
    expect(isDirty(saved)).toBe(false);
    expect([...currentKeys(saved)].sort()).toEqual(['a', 'b']);
  });

  it('adds new keys and ignores keys already in the policy', () => {
    const ws = addKeys(saved, ['c', 'a', 'c']);

    expect(changes(ws)).toEqual({ added: ['c'], removed: [], changed: [] });
    expect([...currentKeys(ws)].sort()).toEqual(['a', 'b', 'c']);
  });

  it('removes a saved key as an unsaved removal, and an added key outright', () => {
    const ws = removeKey(removeKey(addKey(saved, 'c'), 'c'), 'a');

    expect(changes(ws)).toEqual({ added: [], removed: ['a'], changed: [] });
    expect([...currentKeys(ws)]).toEqual(['b']);
    expect(isDirty(ws)).toBe(true);
  });

  it('restores a removed key by undo or by adding it again', () => {
    const removed = removeKey(saved, 'a');

    expect(isDirty(undoRemoval(removed, 'a'))).toBe(false);
    expect(isDirty(addKey(removed, 'a'))).toBe(false);
  });

  it('lists the rows with their state, removed ones included', () => {
    const ws = addKey(removeKey(saved, 'a'), 'c');

    expect(workingRows(ws)).toEqual([
      { key: 'a', state: 'removed', effect: PermissionEffect.Allow, effectChanged: false },
      { key: 'b', state: 'saved', effect: PermissionEffect.Allow, effectChanged: false },
      { key: 'c', state: 'added', effect: PermissionEffect.Allow, effectChanged: false },
    ]);
  });

  it('does not change the input', () => {
    setEffect(removeKey(addKey(saved, 'c'), 'a'), 'b', PermissionEffect.Deny);

    expect(isDirty(saved)).toBe(false);
  });
});

describe('working set effects (GU-103)', () => {
  const saved = startWorkingSet([
    ['a', PermissionEffect.Allow],
    ['d', PermissionEffect.Deny],
  ] as const);

  it('starts with the saved effects', () => {
    expect(effectOf(saved, 'a')).toBe(PermissionEffect.Allow);
    expect(effectOf(saved, 'd')).toBe(PermissionEffect.Deny);
    expect(effectOf(saved, 'x')).toBeUndefined();
    expect(effectCounts(saved)).toEqual({ allowed: 1, denied: 1 });
  });

  it('marks an effect change, and drops it when set back', () => {
    const changed = setEffect(saved, 'a', PermissionEffect.Deny);

    expect(changes(changed)).toEqual({ added: [], removed: [], changed: ['a'] });
    expect(workingRows(changed).find((r) => r.key === 'a')).toEqual({ key: 'a', state: 'saved', effect: PermissionEffect.Deny, effectChanged: true });
    expect(isDirty(setEffect(changed, 'a', PermissionEffect.Allow))).toBe(false);
  });

  it('sets the effect of an added key without marking a change', () => {
    const ws = setEffect(addKey(saved, 'c'), 'c', PermissionEffect.Deny);

    expect(effectOf(ws, 'c')).toBe(PermissionEffect.Deny);
    expect(changes(ws)).toEqual({ added: ['c'], removed: [], changed: [] });
  });

  it('forgets an effect change when the key is removed, and leaves removed keys alone', () => {
    const removed = removeKey(setEffect(saved, 'a', PermissionEffect.Deny), 'a');

    expect(changes(removed)).toEqual({ added: [], removed: ['a'], changed: [] });
    expect(setEffect(removed, 'a', PermissionEffect.Deny)).toBe(removed);
    expect(effectOf(undoRemoval(removed, 'a'), 'a')).toBe(PermissionEffect.Allow);
  });

  it('builds the request with allowed and denied keys, sorted', () => {
    const ws = setEffect(addKeys(setEffect(saved, 'd', PermissionEffect.Allow), ['z', 'b']), 'z', PermissionEffect.Deny);

    expect(toRequest(ws)).toEqual({ permissionKeys: ['a', 'b', 'd'], deniedPermissionKeys: ['z'] });
    expect(effectCounts(ws)).toEqual({ allowed: 3, denied: 1 });
  });

  it('restarts from a saved map (Discard)', () => {
    expect(isDirty(startWorkingSet(setEffect(saved, 'a', PermissionEffect.Deny).saved))).toBe(false);
  });
});

describe('policy editor search', () => {
  it('keeps the list view and the catalogue view apart', () => {
    const search = policyEditorSearchSchema.parse({ page: 2, available: { page: 3, q: 'read', module: 'auth', sort: 'key desc' } });

    expect(toCatalogState(search.available)).toEqual({ page: 3, sort: 'key desc', q: 'read', module: 'auth' });
    expect(policiesListSearch(search)).toEqual({ page: 2, sort: undefined, q: undefined, status: undefined });
  });

  it('drops invalid values and leaves defaults out', () => {
    expect(policyEditorSearchSchema.parse({ available: 'x' }).available).toBeUndefined();
    expect(policyEditorSearchSchema.parse({ available: { module: '' } }).available?.module).toBeUndefined();
    expect(toCatalogState(undefined)).toEqual({ page: 1, sort: undefined, q: undefined, module: undefined });
    expect(toCatalogSearch({ page: 1, q: ' ', module: '' })).toEqual({
      page: undefined,
      sort: undefined,
      q: undefined,
      status: undefined,
      module: undefined,
    });
  });
});
