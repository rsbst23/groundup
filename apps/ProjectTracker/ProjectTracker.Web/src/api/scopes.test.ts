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
import { createProject, listProjects } from './projects';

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
    const child = { levelKey: 'project', scopeId: 'w1', name: 'Case 1' };
    mockFetch({ '/api/scopes/tenant/t1/children?pageNumber=1&pageSize=100&level=project': [ok(page([child]))] });

    const result = await listScopeChildren({ levelKey: 'tenant', scopeId: 't1' }, 'project');

    expect(result.items).toEqual([child]);
  });

  it('enters a scope with set-scope', async () => {
    const mock = mockFetch({ '/auth/csrf': [csrf], '/auth/set-scope': [() => jsonResponse(200, {})] });

    await setScope({ levelKey: 'project', scopeId: 'w1' });

    expect(bodyOf(mock, '/auth/set-scope')).toEqual({ levelKey: 'project', scopeId: 'w1' });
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

  it('creates a project in the session organization', async () => {
    const mock = mockFetch({
      '/auth/csrf': [csrf],
      '/api/projects': [() => jsonResponse(201, { data: { id: 'w1', name: 'Case 1', description: null }, success: true, statusCode: 201 })],
    });

    await expect(createProject({ name: 'Case 1' })).resolves.toEqual({ id: 'w1', name: 'Case 1', description: null });

    expect(bodyOf(mock, '/api/projects')).toEqual({ name: 'Case 1', description: null });
  });

  it('creates a project with a key and a description', async () => {
    const mock = mockFetch({
      '/auth/csrf': [csrf],
      '/api/projects': [() => jsonResponse(201, { data: { id: 'w2', name: 'Web', description: 'Shop', key: 'WEB' }, success: true, statusCode: 201 })],
    });

    await createProject({ name: 'Web', key: 'WEB', description: 'Shop' });

    expect(bodyOf(mock, '/api/projects')).toEqual({ name: 'Web', description: 'Shop', key: 'WEB' });
  });

  it('creates a project with an access level', async () => {
    const mock = mockFetch({
      '/auth/csrf': [csrf],
      '/api/projects': [() => jsonResponse(201, { data: { id: 'w3', name: 'Open', description: null, key: 'OP', accessLevel: 2 }, success: true, statusCode: 201 })],
    });

    await createProject({ name: 'Open', accessLevel: 2 });

    expect(bodyOf(mock, '/api/projects')).toEqual({ name: 'Open', description: null, accessLevel: 2 });
  });

  it('lists the projects the person may open, searched by name or key', async () => {
    const page = { items: [{ id: 'p1', name: 'Web', description: null, key: 'WEB', accessLevel: 0 }], pageNumber: 2, pageSize: 5, totalRecords: 6, totalPages: 2 };
    mockFetch({ '/api/projects?pageNumber=2&pageSize=5&searchTerm=we%20b': [ok(page)], '/api/projects?pageNumber=1&pageSize=25': [ok(page)] });

    await expect(listProjects(2, 5, ' we b ')).resolves.toEqual(page);
    await expect(listProjects()).resolves.toEqual(page);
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
