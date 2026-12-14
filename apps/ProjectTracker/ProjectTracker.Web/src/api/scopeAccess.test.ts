import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { clearCsrfToken } from './csrf';
import { clearInspector } from './inspector';
import { removeMember } from './members';
import { getImplicitRole, setImplicitRole } from './scopeAccess';
import { jsonResponse, mockFetch } from './testing';

beforeEach(() => {
  clearCsrfToken();
  clearInspector();
});
afterEach(() => vi.unstubAllGlobals());

const csrf = () => jsonResponse(200, { token: 'csrf-1' });
const ok = <T>(data: T) => () => jsonResponse(200, { data, success: true, message: 'Success', statusCode: 200 });
const viewer = {
  roleId: 'r1',
  roleName: 'Viewer',
  ownerLevelKey: 'tenant',
  ownerScopeId: 'acme',
  ownerName: 'Acme',
  parentLevelKey: 'tenant',
  parentScopeId: 'acme',
  parentName: 'Acme',
};
const beta = { levelKey: 'workspace', scopeId: 'b/1' };

describe('scope access (GU-116)', () => {
  it('reads the implicit role, or null', async () => {
    mockFetch({ '/api/scopes/workspace/b%2F1/implicit-role': [ok(viewer), ok(null)] });
    expect(await getImplicitRole(beta)).toEqual(viewer);
    expect(await getImplicitRole(beta)).toBeNull();
  });

  it('sets and clears it with PUT and the CSRF token', async () => {
    const mock = mockFetch({ '/auth/csrf': [csrf], '/api/scopes/workspace/b%2F1/implicit-role': [ok(viewer), ok(null)] });
    expect(await setImplicitRole(beta, 'r1')).toEqual(viewer);
    expect(await setImplicitRole(beta, null)).toBeNull();
    const puts = mock.mock.calls.filter((c) => String(c[0]) === '/api/scopes/workspace/b%2F1/implicit-role');
    expect(puts.map((c) => (c[1] as RequestInit).method)).toEqual(['PUT', 'PUT']);
    expect(puts.map((c) => JSON.parse(String((c[1] as RequestInit).body)))).toEqual([{ roleId: 'r1' }, { roleId: null }]);
  });

  it('says whether a removed member keeps the implicit role', async () => {
    mockFetch({ '/auth/csrf': [csrf], '/api/members/u1': [ok({ keepsImplicitRole: true }), ok(null)] });
    expect(await removeMember('u1')).toEqual({ keepsImplicitRole: true });
    expect(await removeMember('u1')).toEqual({ keepsImplicitRole: false });
  });
});
