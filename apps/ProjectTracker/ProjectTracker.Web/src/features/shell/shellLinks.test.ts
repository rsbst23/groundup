import { describe, expect, it } from 'vitest';
import type { MeDto } from '../../api/types';
import { keyProblem } from './projectKey';
import { developerItems, organizationLink, systemItems } from './shellLinks';


function me(overrides: Partial<MeDto> = {}): MeDto {
  return {
    userId: 'u',
    email: 'u@example.com',
    displayName: 'U',
    tenantId: 'a',
    roles: [],
    allPermissions: false,
    permissions: [],
    issuedAt: null,
    expiresAt: null,
    authTime: null,
    ...overrides,
  };
}

const labels = (items: { label: string }[]) => items.map((i) => i.label);

describe('the gear (GU-117)', () => {
  it('System only for System Admins, Developer only in development', () => {
    expect(systemItems(me())).toEqual([]);
    expect(labels(systemItems(me({ isSystemAdmin: true, allPermissions: true })))).toEqual([
      'Members',
      'Roles',
      'Policies',
      'Settings',
      'Settings definitions',
      'Organizations',
      'Sign-in keys',
      'Events',
      'Audit log',
    ]);
    expect(systemItems(me({ isSystemAdmin: true, allPermissions: true }))[5]?.href).toBe('/system/admin/organizations');
    expect(systemItems(me({ isSystemAdmin: true, allPermissions: true }))[6]?.href).toBe('/system/admin/sign-in-keys');
    expect(developerItems(false)).toEqual([]);
    expect(labels(developerItems(true))).toEqual(['Setup', 'Diagnostics', 'Mailbox']);
  });
});

describe('Switch organization (GU-117)', () => {
  const shared = { protocol: 'http:', host: 'localhost:5173' };
  const onAcme = { protocol: 'http:', host: 'acme.localhost:5173' };

  it('a community organization on the shared host, by the router', () => {
    expect(organizationLink({ slug: 'beta', subdomain: null }, shared, null)).toEqual({ href: '/beta/for-you', otherHost: false });
  });

  it('an enterprise organization on its own host', () => {
    expect(organizationLink({ slug: 'big', subdomain: 'big' }, shared, null)).toEqual({ href: 'http://big.localhost:5173/for-you', otherHost: true });
    expect(organizationLink({ slug: 'big', subdomain: 'big' }, onAcme, 'acme')).toEqual({ href: 'http://big.localhost:5173/for-you', otherHost: true });
  });

  it("from an organization's own host, a community organization on the shared host", () => {
    expect(organizationLink({ slug: 'beta', subdomain: null }, onAcme, 'acme')).toEqual({ href: 'http://localhost:5173/beta/for-you', otherHost: true });
  });
});

describe('the New project key (GU-117)', () => {
  it.each([
    ['WEB', null],
    ['A1', null],
    ['', 'A key is needed'],
    ['A', '2 to 10 characters, A to Z and 0 to 9, starting with a letter'],
    ['1A', '2 to 10 characters, A to Z and 0 to 9, starting with a letter'],
    ['WEB-1', '2 to 10 characters, A to Z and 0 to 9, starting with a letter'],
  ])('%s', (key, problem) => {
    expect(keyProblem(key)).toBe(problem);
  });
});
