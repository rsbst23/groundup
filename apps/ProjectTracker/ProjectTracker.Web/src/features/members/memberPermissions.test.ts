import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { clearCsrfToken } from '../../api/csrf';
import { clearInspector } from '../../api/inspector';
import { EffectiveDecision, EffectiveReason, effectiveDecisionLabel } from '../../api/labels';
import { getMember, getMemberPermissions } from '../../api/members';
import { jsonResponse, mockFetch } from '../../api/testing';
import { PermissionEffect, type EffectivePermissionDto, type PermissionSourceDto } from '../../api/types';
import {
  memberPermissionsSearchSchema,
  membersListSearch,
  sourceText,
  toMemberPermissionsSearch,
  toMemberPermissionsState,
  parseAt,
  whyLines,
} from './memberPermissions';

beforeEach(() => {
  clearCsrfToken();
  clearInspector();
});
afterEach(() => vi.unstubAllGlobals());

const ok = <T>(data: T) => () => jsonResponse(200, { data, success: true, message: 'Success', statusCode: 200 });
const page = <T>(items: T[]) => ({ items, pageNumber: 1, pageSize: 25, totalRecords: items.length, totalPages: 1 });

const source = (overrides: Partial<PermissionSourceDto> = {}): PermissionSourceDto => ({
  tenantId: 't1',
  tenantName: 'Acme West',
  roleId: 'r1',
  roleName: 'Auditor',
  policyId: 'p1',
  policyName: 'No settings',
  effect: PermissionEffect.Deny,
  applies: true,
  ...overrides,
});

const row = (overrides: Partial<EffectivePermissionDto> = {}): EffectivePermissionDto => ({
  key: 'settings.read',
  name: 'Read settings',
  module: 'settings',
  effect: EffectiveDecision.Denied,
  reason: EffectiveReason.Policy,
  sources: [source()],
  ...overrides,
});

describe('member permissions API (GU-103)', () => {
  it('reads one member', async () => {
    const member = { userId: 'u/1', email: 'a@example.com', displayName: null, status: 0, roles: [] };
    mockFetch({ '/api/members/u%2F1': [ok(member)] });

    await expect(getMember('u/1')).resolves.toEqual(member);
  });

  it('reads a view of the permissions with the effect and module filters', async () => {
    const mock = mockFetch({
      '/api/members/u1/permissions?pageNumber=2&pageSize=25&sortBy=effect+desc&searchTerm=read&multiValueFilters%5Beffect%5D=1&filters%5Bmodule%5D=auth':
        [ok(page([row()]))],
      '/api/members/u1/permissions?pageNumber=1&pageSize=25': [ok(page([]))],
    });

    expect((await getMemberPermissions('u1', { page: 2, sort: 'effect desc', q: 'read', filters: { status: ['1'] }, module: 'auth' })).items).toHaveLength(1);
    expect((await getMemberPermissions('u1', { page: 1 })).items).toEqual([]);
    expect(mock).toHaveBeenCalledTimes(2);
  });

  it('filters by Allowed (0), which is not left out', async () => {
    mockFetch({ '/api/members/u1/permissions?pageNumber=1&pageSize=25&multiValueFilters%5Beffect%5D=0': [ok(page([]))] });

    await expect(getMemberPermissions('u1', { page: 1, filters: { status: ['0'] } })).resolves.toEqual(page([]));
  });
});

describe('why a permission has its outcome', () => {
  it('names the policy, role and tenant of each grant', () => {
    expect(sourceText(source())).toBe('Denied by policy No settings (role Auditor, Acme West)');
    expect(sourceText(source({ effect: PermissionEffect.Allow, policyName: 'Readers', roleName: 'Editor' }))).toBe(
      'Allowed by policy Readers (role Editor, Acme West)',
    );
  });

  it('names the scope above for a role held through the implicit role (GU-116)', () => {
    expect(
      sourceText(
        source({
          effect: PermissionEffect.Allow,
          policyName: 'Viewers',
          roleName: 'Viewer',
          tenantName: 'Beta',
          implicitFromScopeId: 'acme',
          implicitFromName: 'Acme',
        }),
      ),
    ).toBe('Allowed by policy Viewers (role Viewer as a member of Acme, Beta)');
  });
  it('marks a Deny that does not count, and names the Admin role', () => {
    expect(sourceText(source({ applies: false }))).toBe('Denied by policy No settings (role Auditor, Acme West), not counted: an Admin there');
    expect(sourceText(source({ policyId: null, policyName: null, effect: null, roleName: 'Tenant Admin', tenantName: 'Acme' }))).toBe(
      'Tenant Admin of Acme',
    );
  });

  it('explains System Admin and nothing granted', () => {
    expect(whyLines(row({ effect: EffectiveDecision.Allowed, reason: EffectiveReason.SuperAdmin, sources: [] }))).toEqual([
      'System Admin: allowed everything',
    ]);
    expect(whyLines(row({ effect: EffectiveDecision.NotGranted, reason: EffectiveReason.None, sources: [] }))).toEqual([
      'No policy allows it',
    ]);
    expect(whyLines(row())).toEqual(['Denied by policy No settings (role Auditor, Acme West)']);
  });

  it('labels the outcomes', () => {
    expect([0, 1, 2].map(effectiveDecisionLabel)).toEqual(['Allowed', 'Denied', 'Not granted']);
  });
});

describe('member permissions search', () => {
  it('keeps the members list view and the table view apart', () => {
    const search = memberPermissionsSearchSchema.parse({ page: 3, q: 'ali', permissions: { page: 2, status: '1', module: 'auth', sort: 'effect desc' } });

    expect(membersListSearch(search)).toEqual({ page: 3, sort: undefined, q: 'ali', status: undefined });
    expect(toMemberPermissionsState(search.permissions)).toMatchObject({ page: 2, sort: 'effect desc', filters: { status: ['1'] }, module: 'auth' });
  });

  it('drops invalid values and leaves defaults out', () => {
    expect(memberPermissionsSearchSchema.parse({ permissions: 'x' }).permissions).toBeUndefined();
    expect(toMemberPermissionsState(undefined)).toEqual({ page: 1, sort: undefined, q: undefined, filters: {}, module: undefined });
    expect(toMemberPermissionsSearch({ page: 1, q: ' ', module: '' })).toEqual({
      page: undefined,
      sort: undefined,
      q: undefined,
      status: undefined,
      module: undefined,
    });
  });
});

describe('the explained scope (GU-105)', () => {
  it('reads the at param, or nothing for the current scope', () => {
    expect(parseAt('project:0195b000-0000-7000-8000-00000000a001')).toEqual({
      levelKey: 'project',
      scopeId: '0195b000-0000-7000-8000-00000000a001',
    });
    expect(parseAt(undefined)).toBeUndefined();
  });
});
