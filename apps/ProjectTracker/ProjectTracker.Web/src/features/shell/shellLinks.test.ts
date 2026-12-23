import { describe, expect, it } from 'vitest';
import type { MeDto } from '../../api/types';
import { keyProblem } from './projectKey';
import { developerItems, organizationItems, organizationLink, projectItems, systemItems } from './shellLinks';

const system = { levelKey: 'system', scopeId: 's', name: 'System', key: null };
const acme = { levelKey: 'tenant', scopeId: 'a', name: 'Acme', key: 'acme' };
const web = { levelKey: 'project', scopeId: 'w', name: 'Web', key: 'WEB' };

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
const enabled = (items: { label: string; enabled: boolean }[]) => items.filter((i) => i.enabled).map((i) => i.label);

describe('the gear (GU-117)', () => {
  it("lists the organization's pages at its addresses", () => {
    const items = organizationItems(acme, [system], me({ allPermissions: true }));

    expect(labels(items)).toEqual(['Members', 'Invitations', 'Join links', 'Roles', 'Policies', 'Settings', 'Projects', 'Events', 'Audit log']);
    expect(items.find((i) => i.label === 'Join links')?.href).toBe('/acme/admin/join-links');
    expect(items.find((i) => i.label === 'Events')?.href).toBe('/acme/admin/events');
    expect(enabled(items)).toHaveLength(9);
  });

  it("puts an enterprise organization's Sign-in after Join links (GU-69 part 2)", () => {
    const bigco = { ...acme, tags: ['enterprise'] };
    const items = organizationItems(bigco, [system], me({ permissions: ['auth.sign-in.read'] }));
    expect(labels(items)).toEqual(['Members', 'Invitations', 'Join links', 'Sign-in', 'Roles', 'Policies', 'Settings', 'Projects', 'Events', 'Audit log']);
    expect(items.find((i) => i.label === 'Sign-in')).toMatchObject({ href: '/acme/admin/sign-in', enabled: true });
    expect(labels(organizationItems(acme, [system], me()))).not.toContain('Sign-in');
  });

  it('disables what the person may not open, saying which permission it needs', () => {
    const items = organizationItems(acme, [system], me({ permissions: ['auth.roles.read'] }));

    expect(enabled(items)).toEqual(['Roles', 'Settings', 'Projects']);
    expect(items.find((i) => i.label === 'Invitations')?.reason).toBe('Needs the permission auth.invitations.read');
  });

  it('a child organization also has Access', () => {
    const items = organizationItems({ ...acme, key: 'acme-west' }, [acme, system], me({ allPermissions: true }));

    expect(labels(items).slice(0, 2)).toEqual(['Members', 'Access']);
    expect(items[1]?.href).toBe('/acme-west/admin/access');
  });

  it('opens Members to someone who may only add people', () => {
    const items = organizationItems(acme, [system], me({ permissions: ['auth.roles.assign'] }));

    expect(items.find((i) => i.label === 'Members')?.enabled).toBe(true);
  });

  it('a Deny closes an item the Admin role would open', () => {
    const items = organizationItems(acme, [system], me({ permissions: ['auth.roles.read'], deniedPermissions: ['auth.roles.read'] }));

    expect(items.find((i) => i.label === 'Roles')?.enabled).toBe(false);
  });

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

describe('Project settings (GU-117)', () => {
  it("lists the project's pages at its addresses, with Access when its parent can give a role", () => {
    const items = projectItems(web, [acme, system], me({ allPermissions: true }), true);

    expect(labels(items)).toEqual(['Details', 'Areas', 'Members', 'Access', 'Roles', 'Policies', 'Settings']);
    expect(items[0]?.href).toBe('/acme/projects/WEB/admin/project');
    expect(items[3]?.href).toBe('/acme/projects/WEB/admin/access');
    expect(labels(projectItems(web, [acme, system], me({ allPermissions: true }), false))).not.toContain('Access');
  });

  it('signed out or elsewhere, only the pages without a permission', () => {
    expect(enabled(projectItems(web, [acme, system], null, true))).toEqual(['Details', 'Areas', 'Access', 'Settings']);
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
