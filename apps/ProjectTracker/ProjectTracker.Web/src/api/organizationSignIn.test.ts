import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { getHostSignIn, login } from './auth';
import { clearCsrfToken } from './csrf';
import { clearInspector } from './inspector';
import { getOrganizationSignIn, JoinPolicy, joinPolicyLabel, updateOrganizationSignIn } from './organizationSignIn';
import { jsonResponse, mockFetch } from './testing';

beforeEach(() => {
  clearCsrfToken();
  clearInspector();
});

afterEach(() => vi.unstubAllGlobals());

const ok = (data: unknown) => () => jsonResponse(200, { data, success: true, message: 'Success', statusCode: 200 });
const csrf = () => jsonResponse(200, { token: 'csrf-1' });

describe('an enterprise organization sign-in (GU-69 part 2)', () => {
  it('reads the settings', async () => {
    const settings = { joinPolicy: JoinPolicy.Open, identityProviderAlias: 'corp', consoleUrl: 'http://localhost:8080/admin/org-1/console/' };
    mockFetch({ '/api/organizations/sign-in': [ok(settings)] });
    await expect(getOrganizationSignIn()).resolves.toEqual(settings);
  });

  it('changes them with a PUT of the policy and the alias', async () => {
    const mock = mockFetch({ '/auth/csrf': [csrf], '/api/organizations/sign-in': [ok({ joinPolicy: 1, identityProviderAlias: null, consoleUrl: null })] });
    await updateOrganizationSignIn({ joinPolicy: JoinPolicy.PreRegisteredOnly, identityProviderAlias: null });
    const call = mock.mock.calls.find((c) => String(c[0]) === '/api/organizations/sign-in');
    expect((call?.[1] as RequestInit).method).toBe('PUT');
    expect(JSON.parse(String((call?.[1] as RequestInit).body))).toEqual({ joinPolicy: 1, identityProviderAlias: null });
  });

  it('names the policies', () => {
    expect(joinPolicyLabel(JoinPolicy.PreRegisteredOnly)).toBe('Invited people only');
    expect(joinPolicyLabel(JoinPolicy.Open)).toBe('Anyone the company sign-in lets in');
  });

  it('reads how to sign in on this host', async () => {
    const host = { organizationName: 'BigCo', enterprise: true, companySignIn: true };
    mockFetch({ '/auth/host': [() => jsonResponse(200, host)] });
    await expect(getHostSignIn()).resolves.toEqual(host);
  });

  it('asks for the password sign-in', async () => {
    const mock = mockFetch({ '/auth/csrf': [csrf], '/auth/login?passwordSignIn=true&returnUrl=%2Fsession': [() => jsonResponse(200, { redirectUrl: 'http://kc' })] });
    await login({ returnUrl: '/session', passwordSignIn: true });
    expect(mock.mock.calls.some((c) => String(c[0]).startsWith('/auth/login?passwordSignIn=true'))).toBe(true);
  });
});
