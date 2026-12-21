import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { clearCsrfToken } from './csrf';
import {
  addressOf,
  createEnterpriseOrganization,
  creationRefusal,
  getEnterpriseCreationOptions,
  getEnterpriseRealmStatus,
  getFirstAdminInvitation,
  inviteFirstAdmin,
  listCreatedByMe,
  resendFirstAdminInvitation,
  revokeFirstAdminInvitation,
  suggestSlug,
} from './enterprise';
import { clearInspector } from './inspector';
import { jsonResponse, mockFetch } from './testing';

beforeEach(() => {
  clearCsrfToken();
  clearInspector();
});

afterEach(() => vi.unstubAllGlobals());

const ok = (data: unknown, statusCode = 200) => () => jsonResponse(statusCode, { data, success: true, message: 'Success', statusCode });
const csrf = () => jsonResponse(200, { token: 'csrf-1' });

describe('enterprise organization endpoints (GU-69)', () => {
  it('reads the realm status of an organization (GU-69 part 2)', async () => {
    const status = { registrationClosedAt: '2026-12-21T10:00:00Z', consoleUrl: 'http://localhost:8080/admin/org-1/console/' };
    mockFetch({ '/api/organizations/enterprise/t1/realm-status': [ok(status)] });
    await expect(getEnterpriseRealmStatus('t1')).resolves.toEqual(status);
  });

  it('reads the creation options', async () => {
    const options = { allowed: true, reasonCode: null, addressPattern: 'http://{slug}.localhost:5173' };
    mockFetch({ '/api/organizations/enterprise/creation': [ok(options)] });

    await expect(getEnterpriseCreationOptions()).resolves.toEqual(options);
  });

  it('creates one with a POST of the name, slug and email', async () => {
    const created = { id: 't1', name: 'Acme', slug: 'acme', address: 'http://acme.localhost:5173', firstAdminEmail: 'a@acme.example', firstAdminInvitationSent: true, firstAdminAcceptUrl: 'http://acme.localhost:5173/invite/tok' };
    const mock = mockFetch({ '/auth/csrf': [csrf], '/api/organizations/enterprise': [ok(created, 201)] });

    await expect(createEnterpriseOrganization({ name: 'Acme', slug: 'acme', firstAdminEmail: 'a@acme.example' })).resolves.toEqual(created);

    const call = mock.mock.calls.find((c) => String(c[0]) === '/api/organizations/enterprise');
    expect((call?.[1] as RequestInit).method).toBe('POST');
    expect(JSON.parse(String((call?.[1] as RequestInit).body))).toEqual({ name: 'Acme', slug: 'acme', firstAdminEmail: 'a@acme.example' });
  });

  it('reads, resends, revokes and invites the first admin', async () => {
    const invitation = { id: 'i1', email: 'a@acme.example', status: 0 };
    const sent = { invitation, acceptUrl: 'http://acme.localhost:5173/invite/tok' };
    const path = '/api/organizations/enterprise/t1/first-admin-invitation';
    const mock = mockFetch({
      '/auth/csrf': [csrf],
      [path]: [ok(invitation), ok(sent, 201)],
      '/api/organizations/enterprise/created-by-me': [ok([{ id: 't1', name: 'Acme', slug: 'acme', address: null, firstAdminInvitation: invitation }])],
      [`${path}/resend`]: [ok(sent)],
      [`${path}/revoke`]: [ok(null)],
    });

    await expect(getFirstAdminInvitation('t1')).resolves.toEqual(invitation);
    await expect(listCreatedByMe()).resolves.toEqual([{ id: 't1', name: 'Acme', slug: 'acme', address: null, firstAdminInvitation: invitation }]);
    await expect(resendFirstAdminInvitation('t1')).resolves.toEqual(sent);
    await expect(revokeFirstAdminInvitation('t1')).resolves.toBeUndefined();
    await expect(inviteFirstAdmin('t1', 'next@acme.example')).resolves.toEqual(sent);

    const invite = mock.mock.calls.filter((c) => String(c[0]) === path).at(-1);
    expect(JSON.parse(String((invite?.[1] as RequestInit).body))).toEqual({ email: 'next@acme.example' });
  });
});

describe('suggestSlug', () => {
  it.each([
    ['Acme', 'acme'],
    ['Acme West, Inc.', 'acme-west-inc'],
    ['  Café Société  ', 'cafe-societe'],
    ['--Big__Co--', 'big-co'],
    ['', ''],
  ])('%s becomes %s', (name, slug) => expect(suggestSlug(name)).toBe(slug));

  it('stops at 63 characters, a host label, without a trailing hyphen', () => {
    const slug = suggestSlug(`${'a'.repeat(62)} b`);
    expect(slug).toBe('a'.repeat(62));
    expect(suggestSlug('x'.repeat(80))).toHaveLength(63);
  });
});

describe('addressOf and creationRefusal', () => {
  it('fills the slug into the pattern, or nothing without one', () => {
    expect(addressOf('http://{slug}.localhost:5173', 'acme')).toBe('http://acme.localhost:5173');
    expect(addressOf(null, 'acme')).toBeNull();
    expect(addressOf('http://{slug}.localhost:5173', '')).toBeNull();
  });

  it('says why creation is not offered', () => {
    expect(creationRefusal('EMAIL_NOT_VERIFIED')).toContain('Verify your email');
    expect(creationRefusal('ENTERPRISE_NOT_CONFIGURED')).toContain('not set up');
    expect(creationRefusal(null)).toContain('not available');
  });
});
