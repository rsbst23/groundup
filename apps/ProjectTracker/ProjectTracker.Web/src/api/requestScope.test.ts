import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { getMe } from './auth';
import { apiFetch } from './client';
import { clearCsrfToken } from './csrf';
import { ApiError } from './errors';
import { clearInspector } from './inspector';
import { getRequestScope, isScopeKey, scopeHeaderApplies, setRequestScope, subscribeRequestScope } from './requestScope';
import { emptyResponse, headersOf, jsonResponse, mockFetch } from './testing';

const scope = 'workspace:0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b';

beforeEach(() => {
  setRequestScope(null);
  clearCsrfToken();
  clearInspector();
});
afterEach(() => vi.unstubAllGlobals());

describe('isScopeKey', () => {
  it('accepts {levelKey}:{guid}', () => {
    expect(isScopeKey(scope)).toBe(true);
    expect(isScopeKey('tenant:0190A1B2-C3D4-7E5F-8A9B-0C1D2E3F4A5B')).toBe(true);
  });

  it.each(['', 'workspace', 'workspace:', ':0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b', 'workspace:not-a-guid', 'a b:0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b'])(
    'refuses %j',
    (value) => {
      expect(isScopeKey(value)).toBe(false);
    },
  );
});

describe('scopeHeaderApplies', () => {
  it.each(['/api/members', '/api/scopes/tree?x=1', '/auth/me', '/auth/me?x=1'])('applies to %s', (path) => {
    expect(scopeHeaderApplies(path)).toBe(true);
  });

  it.each(['/auth/me/tenants', '/auth/me/scopes', '/auth/set-scope', '/auth/refresh', '/auth', '/setup', '/setup/status'])(
    'does not apply to %s (the API ignores it there)',
    (path) => {
      expect(scopeHeaderApplies(path)).toBe(false);
    },
  );
});

describe('the tab scope', () => {
  it('tells subscribers when it changes, not when it is set again', () => {
    const listener = vi.fn();
    const unsubscribe = subscribeRequestScope(listener);
    setRequestScope(scope);
    setRequestScope(scope);
    unsubscribe();
    setRequestScope(null);
    expect(listener).toHaveBeenCalledTimes(1);
    expect(getRequestScope()).toBeNull();
  });
});

describe('apiFetch and the tab scope', () => {
  it('sends X-GroundUp-Scope with the tab scope', async () => {
    const fetchMock = mockFetch({ '/api/members': [() => jsonResponse(200, {})] });
    setRequestScope(scope);
    await apiFetch('/api/members');
    expect(headersOf(fetchMock, 0)['X-GroundUp-Scope']).toBe(scope);
  });

  it('sends nothing without a tab scope, or on /auth/* and /setup/*', async () => {
    const fetchMock = mockFetch({
      '/api/members': [() => jsonResponse(200, {})],
      '/auth/me/tenants': [() => jsonResponse(200, [])],
      '/setup/status': [() => jsonResponse(200, {})],
    });
    await apiFetch('/api/members');
    setRequestScope(scope);
    await apiFetch('/auth/me/tenants');
    await apiFetch('/setup/status');
    for (const index of [0, 1, 2]) {
      expect(headersOf(fetchMock, index)['X-GroundUp-Scope']).toBeUndefined();
    }
  });

  it('an explicit scope wins over the tab scope; null sends none', async () => {
    const other = 'tenant:0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5c';
    const fetchMock = mockFetch({ '/api/members': [() => jsonResponse(200, {}), () => jsonResponse(200, {})] });
    setRequestScope(scope);
    await apiFetch('/api/members', { scope: other });
    await apiFetch('/api/members', { scope: null });
    expect(headersOf(fetchMock, 0)['X-GroundUp-Scope']).toBe(other);
    expect(headersOf(fetchMock, 1)['X-GroundUp-Scope']).toBeUndefined();
  });
});

describe('getMe in a scope', () => {
  it('sends the scope it is asked for', async () => {
    const fetchMock = mockFetch({ '/auth/me': [() => jsonResponse(200, { userId: 'u1' })] });
    await getMe(undefined, scope);
    expect(headersOf(fetchMock, 0)['X-GroundUp-Scope']).toBe(scope);
  });

  it('is null for a plain 401 (signed out)', async () => {
    mockFetch({ '/auth/me': [() => emptyResponse(401)] });
    await expect(getMe(undefined, scope)).resolves.toBeNull();
  });

  it('throws SCOPE_NOT_FOUND and REAUTH_REQUIRED: the user is still signed in', async () => {
    mockFetch({
      '/auth/me': [
        () => jsonResponse(404, { success: false, message: 'Scope not found.', errorCode: 'SCOPE_NOT_FOUND', statusCode: 404 }),
        () => jsonResponse(401, { success: false, message: 'Sign in there.', errorCode: 'REAUTH_REQUIRED', statusCode: 401 }),
      ],
    });
    await expect(getMe(undefined, scope)).rejects.toMatchObject({ status: 404, errorCode: 'SCOPE_NOT_FOUND' });
    await expect(getMe(undefined, scope)).rejects.toBeInstanceOf(ApiError);
  });
});
