import { describe, expect, it } from 'vitest';
import type { MeDto } from '../../api/types';
import { safeHref } from './lastOrganization';
import { areaForRoute, firstPage, isOrganizationAdmin, organizationArea, personalArea, projectArea, selects, systemArea, type SettingsArea } from './settingsAreas';

const system = { levelKey: 'system', scopeId: 's', name: 'System', key: null };
const acme = { levelKey: 'tenant', scopeId: 'a', name: 'Acme', key: 'acme' };
const bigco = { levelKey: 'tenant', scopeId: 'b', name: 'BigCo', key: 'bigco', tags: ['enterprise'] };
const acmeWest = { levelKey: 'tenant', scopeId: 'aw', name: 'Acme West', key: 'acme-west' };
const web = { levelKey: 'project', scopeId: 'w', name: 'Website', key: 'WEB' };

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
const admin = me({ allPermissions: true });

/** The area as `Group: Page, Page` lines, for readable expectations. */
function outline(area: SettingsArea): string[] {
  return area.groups.map((group) => `${group.title ?? '-'}: ${group.entries.map((e) => e.label).join(', ')}`);
}

describe('Organization settings (GU-166)', () => {
  it("a standard organization's groups, in order, at their addresses", () => {
    const area = organizationArea(acme, [system], admin);
    expect(area.title).toBe('Organization settings');
    expect(area.subtitle).toBe('Acme');
    expect(outline(area)).toEqual([
      'Organization: Projects',
      'People: Members, Invitations, Join links',
      'Access control: Roles, Policies',
      'Configuration: Settings',
      'Activity: Audit log, Events',
    ]);
    expect(area.groups[1]?.entries.find((e) => e.label === 'Join links')?.href).toBe('/acme/admin/join-links');
  });

  it('an enterprise organization has Sign-in and no Join links (GU-162)', () => {
    const area = organizationArea(bigco, [system], admin);
    expect(outline(area).slice(0, 2)).toEqual(['Organization: Sign-in, Projects', 'People: Members, Invitations']);
    expect(area.groups[0]?.entries[0]?.href).toBe('/bigco/admin/sign-in');
  });

  it('a child organization has Access', () => {
    const area = organizationArea(acmeWest, [acme, system], admin);
    expect(outline(area)[1]).toBe('People: Members, Invitations, Join links, Access');
    expect(area.groups[1]?.entries[3]?.href).toBe('/acme-west/admin/access');
  });

  it('leaves out the pages the person may not open (Q2), and the groups left empty', () => {
    const area = organizationArea(acme, [system], me({ permissions: ['auth.roles.read'] }));
    expect(outline(area)).toEqual(['Organization: Projects', 'Access control: Roles', 'Configuration: Settings']);
  });

  it('opens Members to someone who may only add people, and a Deny closes a page', () => {
    expect(outline(organizationArea(acme, [system], me({ permissions: ['auth.roles.assign'] })))[1]).toBe('People: Members');
    const denied = me({ allPermissions: true, deniedPermissions: ['auth.roles.read'] });
    expect(outline(organizationArea(acme, [system], denied))[2]).toBe('Access control: Policies');
  });

  it('opens on the first page the person may open', () => {
    expect(firstPage(organizationArea(bigco, [system], admin))).toBe('/bigco/admin/sign-in');
    expect(firstPage(organizationArea(acme, [system], admin))).toBe('/acme/admin/projects');
  });

  it('is for administrators (Q9): Projects, Settings and Access do not count', () => {
    expect(isOrganizationAdmin(acme, [system], me())).toBe(false);
    expect(isOrganizationAdmin(acmeWest, [acme, system], me())).toBe(false);
    expect(isOrganizationAdmin(acme, [system], me({ permissions: ['events.read'] }))).toBe(true);
    expect(isOrganizationAdmin(acme, [system], me({ permissions: ['auth.roles.assign'] }))).toBe(true);
    // Join links do not exist in an enterprise organization, so its permission alone does not count there
    expect(isOrganizationAdmin(bigco, [system], me({ permissions: ['auth.joinlinks.read'] }))).toBe(false);
    expect(isOrganizationAdmin(acme, [system], null)).toBe(false);
  });
});

describe('Project settings (GU-166)', () => {
  it("a project's pages, one group without a heading", () => {
    const area = projectArea(web, [acme, system], admin, true);
    expect(area.title).toBe('Project settings');
    expect(area.subtitle).toBe('Website');
    expect(outline(area)).toEqual(['-: Details, Areas, Members, Access, Roles, Policies, Settings']);
    expect(firstPage(area)).toBe('/acme/projects/WEB/admin/project');
  });

  it('Access only where the parent can give its members a role', () => {
    expect(outline(projectArea(web, [acme, system], admin, false))).toEqual(['-: Details, Areas, Members, Roles, Policies, Settings']);
  });

  it('leaves out what the person may not open', () => {
    expect(outline(projectArea(web, [acme, system], me(), true))).toEqual(['-: Details, Areas, Access, Settings']);
  });
});

describe('the area of a route (GU-166)', () => {
  it.each([
    ['/$org/admin/members', 'organization'],
    ['/$org/admin/roles/', 'organization'],
    ['/$org/admin/members_/$userId/permissions', 'organization'],
    ['/$org/projects/$key/admin/project', 'project'],
    ['/$org/projects/$key/admin/roles/$roleId', 'project'],
    ['/system/admin/settings-definitions', 'system'],
    ['/session', 'personal'],
    ['/$org/for-you', null],
    ['/$org/projects/$key/issues', null],
    ['/$org/projects/', null],
    ['/system/', null],
  ])('%s is in %s', (routeId, area) => {
    expect(areaForRoute(routeId)).toBe(area);
  });
});

describe('the current entry (GU-166)', () => {
  it('selects the page itself', () => {
    expect(selects('/acme/admin/roles', '/acme/admin/roles', true)).toBe(true);
    expect(selects('/acme/admin/roles/', '/acme/admin/roles', false)).toBe(true);
  });

  it("with prefix, selects its detail pages (G6) at every level", () => {
    expect(selects('/acme/admin/roles/r1', '/acme/admin/roles', true)).toBe(true);
    expect(selects('/acme/admin/policies/p1', '/acme/admin/policies', true)).toBe(true);
    expect(selects('/acme/admin/members/u1/permissions', '/acme/admin/members', true)).toBe(true);
    expect(selects('/acme/projects/WEB/admin/settings/app.theme', '/acme/projects/WEB/admin/settings', true)).toBe(true);
    expect(selects('/system/admin/roles/r1', '/system/admin/roles', true)).toBe(true);
  });

  it('without prefix, or on a page that only starts with the same letters, does not', () => {
    expect(selects('/acme/admin/roles/r1', '/acme/admin/roles', false)).toBe(false);
    expect(selects('/system/admin/settings-definitions', '/system/admin/settings', true)).toBe(false);
    expect(selects('/acme/admin/projects', '/acme/projects', true)).toBe(false);
  });
});

describe('System administration (GU-166)', () => {
  it("a System Admin's groups, in order, opening on Organizations", () => {
    const area = systemArea(me({ isSystemAdmin: true, allPermissions: true }));
    expect(area.title).toBe('System administration');
    expect(outline(area)).toEqual([
      'Organizations: Organizations',
      'People and access: Members, Roles, Policies',
      'Configuration: Settings, Setting definitions, Sign-in keys',
      'Activity: Audit log, Events',
    ]);
    expect(firstPage(area)).toBe('/system/admin/organizations');
    expect(area.groups[2]?.entries[1]?.href).toBe('/system/admin/settings-definitions');
  });

  it('has nothing for anyone else', () => {
    expect(systemArea(me({ allPermissions: true })).groups).toEqual([]);
    expect(systemArea(null).groups).toEqual([]);
  });
});

describe('Back to your work (GU-166)', () => {
  it('keeps only an address in this app', () => {
    expect(safeHref('/acme/for-you')).toBe('/acme/for-you');
    expect(safeHref(null)).toBeNull();
    expect(safeHref('https://evil.example/for-you')).toBeNull();
    expect(safeHref('//evil.example/for-you')).toBeNull();
    expect(safeHref('acme/for-you')).toBeNull();
  });
});

describe('Personal settings (GU-166)', () => {
  it('one page, Profile, at the Session page', () => {
    const area = personalArea();
    expect(outline(area)).toEqual(['-: Profile']);
    expect(firstPage(area)).toBe('/session');
  });
});
