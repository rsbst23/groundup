import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { setScope } from './auth';
import { clearCsrfToken } from './csrf';
import { clearInspector } from './inspector';
import {
  addMemberRole,
  addMembers,
  addSystemMember,
  listGrantableRoles,
  listMemberCandidates,
  listSystemMembers,
  removeSystemMember,
} from './members';
import { getScopeTree, listScopeChildren, searchScopeTree } from './scopes';
import { jsonResponse, mockFetch } from './testing';
import { createWorkspace } from './workspaces';

beforeEach(() => {
  clearCsrfToken();
  clearInspector();
});

afterEach(() => vi.unstubAllGlobals());

const ok = (data: unknown) => () => jsonResponse(200, { data, success: true, message: 'Success', statusCode: 200 });
const page = (items: unknown[]) => ({ items, pageNumber: 1, pageSize: 100, totalRecords: items.length, totalPages: 1 });
const csrf = () => jsonResponse(200, { token: 'csrf-1' });

function bodyOf(mock: ReturnType<typeof mockFetch>, url: string): unknown {
  const found = mock.mock.calls.find((c) => String(c[0]) === url);
  return JSON.parse(String((found?.[1] as RequestInit).body));
}

describe('scope endpoints (GU-105)', () => {
  it('reads the tree and searches it', async () => {
    const node = { levelKey: 'tenant', scopeId: 't1', name: 'Acme', parentLevelKey: 'system', parentScopeId: 's', canEnter: true };
    mockFetch({
      '/api/scopes/tree': [ok([node])],
      '/api/scopes/tree/search?q=Ac+me': [ok([node])],
    });

    await expect(getScopeTree()).resolves.toEqual([node]);
    await expect(searchScopeTree('Ac me')).resolves.toEqual([node]);
  });

  it('asks for one level of children under a parent', async () => {
    const child = { levelKey: 'workspace', scopeId: 'w1', name: 'Case 1' };
    mockFetch({ '/api/scopes/tenant/t1/children?pageNumber=1&pageSize=100&level=workspace': [ok(page([child]))] });

    const result = await listScopeChildren({ levelKey: 'tenant', scopeId: 't1' }, 'workspace');

    expect(result.items).toEqual([child]);
  });

  it('enters a scope with set-scope', async () => {
    const mock = mockFetch({ '/auth/csrf': [csrf], '/auth/set-scope': [() => jsonResponse(200, {})] });

    await setScope({ levelKey: 'workspace', scopeId: 'w1' });

    expect(bodyOf(mock, '/auth/set-scope')).toEqual({ levelKey: 'workspace', scopeId: 'w1' });
  });

  it('gives a role at another scope, and manages System members', async () => {
    const mock = mockFetch({
      '/auth/csrf': [csrf],
      '/api/members/u1/roles/r1?level=system&scope=s1': [ok({ id: 'a1' })],
      '/api/system/members': [ok({ id: 'm1', userId: 'u2' })],
      '/api/system/members/u2': [ok(null)],
      '/api/system/members?pageNumber=1&pageSize=25': [ok(page([]))],
      '/api/members/grantable-roles': [ok([{ id: 'r1', name: 'System Admin' }])],
    });

    await addMemberRole('u1', 'r1', { levelKey: 'system', scopeId: 's1' });
    await addSystemMember('ops@example.com');
    await removeSystemMember('u2');
    await listSystemMembers({ page: 1 });
    await expect(listGrantableRoles()).resolves.toEqual([{ id: 'r1', name: 'System Admin' }]);

    expect(bodyOf(mock, '/api/system/members')).toEqual({ email: 'ops@example.com' });
  });

  it('creates a workspace in the session organization', async () => {
    const mock = mockFetch({
      '/auth/csrf': [csrf],
      '/api/workspaces': [() => jsonResponse(201, { data: { id: 'w1', name: 'Case 1', description: null }, success: true, statusCode: 201 })],
    });

    await expect(createWorkspace('Case 1')).resolves.toEqual({ id: 'w1', name: 'Case 1', description: null });

    expect(bodyOf(mock, '/api/workspaces')).toEqual({ name: 'Case 1', description: null });
  });

  it('lists the people who could be added and adds several at once', async () => {
    const outcome = { userId: 'u1', added: true, roleGiven: true, errorCode: null, message: null };
    const mock = mockFetch({
      '/api/members/candidates?pageNumber=1&pageSize=25&searchTerm=lee': [ok(page([]))],
      '/auth/csrf': [csrf],
      '/api/members/bulk': [ok([outcome])],
    });

    await listMemberCandidates({ page: 1, q: 'lee' });
    await expect(addMembers(['u1'], 'r1')).resolves.toEqual([outcome]);

    expect(bodyOf(mock, '/api/members/bulk')).toEqual({ userIds: ['u1'], roleId: 'r1' });
  });
});
